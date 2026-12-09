using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;

namespace MyShell.EventDelivery;

/// <summary>Applies one received event inside the consumer's own SQLite transaction.</summary>
public delegate Task EventApplier(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct);

/// <summary>Applies a source's snapshot (its JSON body, which carries its outbox <c>position</c>) inside the consumer's own SQLite transaction.</summary>
public delegate Task SnapshotApplier(SqliteConnection connection, SqliteTransaction transaction, JsonElement snapshot, CancellationToken ct);

/// <summary>
/// Reads a widget's durable consumer (named after the widget) on a source's stream, at least once. Each event is applied
/// and recorded in the inbox in one transaction, then acknowledged: a redelivery after a crash changes nothing. An event
/// that fails to apply is redelivered after <see cref="RetryDelay"/>; one that is not a CloudEvent is set aside.
/// With a <see cref="Bootstrap"/> applier it first fills its copy, once, from the source's snapshot.
/// </summary>
public sealed class EventConsumer(string source, string consumer, Func<SqliteConnection> open, EventApplier apply)
{
    public string Source { get; } = source;

    /// <summary>Test seam: runs after the commit and before the acknowledgement, the window a crash can fall into.</summary>
    internal Func<CloudEvent, Task>? BeforeAcknowledge { get; init; }

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Applies the source's snapshot before the first event; null when the copy starts empty.</summary>
    public SnapshotApplier? Bootstrap { get; init; }

    /// <summary>
    /// Asks the runtime for the source's snapshot until it is applied, unless one was applied before. The snapshot and its
    /// position are recorded in one transaction, so later events at or below the position are skipped.
    /// </summary>
    public async Task BootstrapAsync(INatsConnection connection, CancellationToken ct)
    {
        if (Bootstrap is not { } bootstrap || await IsBootstrappedAsync(ct).ConfigureAwait(false)) return;
        while (true)
        {
            try
            {
                var reply = await connection.RequestAsync<byte[], byte[]>(EventNaming.SnapshotSubject(Source), [], cancellationToken: ct).ConfigureAwait(false);
                if (!reply.HasNoResponders && !IsWaiting(reply) && reply.Data is { } body)
                {
                    await ApplySnapshotAsync(body, ct).ConfigureAwait(false);
                    return;
                }
            }
            // No runtime listening, no reply in time, or a snapshot that cannot be applied: ask again later.
            catch (Exception error) when (error is not OperationCanceledException) { }
            await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
        }
    }

    private static bool IsWaiting(NatsMsg<byte[]> reply) =>
        reply.Headers?.TryGetValue(EventNaming.SnapshotStatusHeader, out var status) == true && status == EventNaming.SnapshotWaiting;

    /// <summary>Applies a snapshot body with <see cref="Bootstrap"/> and records its position, in one transaction.</summary>
    public async Task ApplySnapshotAsync(byte[] body, CancellationToken ct)
    {
        var bootstrap = Bootstrap ?? throw new InvalidOperationException("This consumer does not bootstrap from a snapshot.");
        using var document = JsonDocument.Parse(body);
        var position = document.RootElement.GetProperty("position").GetInt64();
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        // Immediate: an applier reads then writes, and must not fail upgrading its lock behind another writer.
        await using var transaction = connection.BeginTransaction(deferred: false);
        await SqliteInbox.EnsureAsync(connection, transaction, ct).ConfigureAwait(false);
        await bootstrap(connection, transaction, document.RootElement, ct).ConfigureAwait(false);
        await SqliteInbox.SetPositionAsync(connection, transaction, Source, position, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    private async Task<bool> IsBootstrappedAsync(CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await SqliteInbox.EnsureAsync(connection, null, ct).ConfigureAwait(false);
        return await SqliteInbox.IsBootstrappedAsync(connection, null, Source, ct).ConfigureAwait(false);
    }

    public async Task<bool> ApplyAsync(CloudEvent received, CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        // Immediate: an applier reads then writes, and must not fail upgrading its lock behind another writer.
        await using var transaction = connection.BeginTransaction(deferred: false);
        await SqliteInbox.EnsureAsync(connection, transaction, ct).ConfigureAwait(false);
        if (!await SqliteInbox.TryRecordAsync(connection, transaction, received, ct).ConfigureAwait(false)) return false;
        await apply(connection, transaction, received, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Records that a snapshot of the source, taken at this position, has been applied.</summary>
    public async Task BootstrappedAsync(long position, CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        // Immediate: an applier reads then writes, and must not fail upgrading its lock behind another writer.
        await using var transaction = connection.BeginTransaction(deferred: false);
        await SqliteInbox.EnsureAsync(connection, transaction, ct).ConfigureAwait(false);
        await SqliteInbox.SetPositionAsync(connection, transaction, Source, position, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task<long> PositionAsync(CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await SqliteInbox.EnsureAsync(connection, null, ct).ConfigureAwait(false);
        return await SqliteInbox.PositionAsync(connection, null, Source, ct).ConfigureAwait(false);
    }

    /// <summary>Consumes until cancelled; broker failures are retried after <see cref="RetryDelay"/>.</summary>
    public async Task RunAsync(INatsJSContext js, CancellationToken ct)
    {
        try
        {
            await BootstrapAsync(js.Connection, ct).ConfigureAwait(false);
            while (true)
            {
                try
                {
                    var durable = await js.GetConsumerAsync(Source, consumer, ct).ConfigureAwait(false);
                    await foreach (var message in durable.ConsumeAsync<byte[]>(cancellationToken: ct).ConfigureAwait(false))
                        await HandleAsync(message, ct).ConfigureAwait(false);
                }
                catch (NatsException) { await Task.Delay(RetryDelay, ct).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task HandleAsync(INatsJSMsg<byte[]> message, CancellationToken ct)
    {
        CloudEvent received;
        try { received = CloudEvent.Parse(message.Data); }
        catch (FormatException)
        {
            // Redelivering a malformed message can never succeed and would hold back every later event.
            await message.AckTerminateAsync(cancellationToken: ct).ConfigureAwait(false);
            return;
        }
        try { await ApplyAsync(received, ct).ConfigureAwait(false); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await message.NakAsync(delay: RetryDelay, cancellationToken: ct).ConfigureAwait(false);
            return;
        }
        if (BeforeAcknowledge is { } beforeAcknowledge) await beforeAcknowledge(received).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        await message.AckAsync(cancellationToken: ct).ConfigureAwait(false);
    }
}
