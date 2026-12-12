using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;

namespace MyShell.EventDelivery;

/// <summary>Applies one received event inside the consumer's own SQLite transaction.</summary>
public delegate Task EventApplier(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct);

/// <summary>Applies every page of a source's snapshot (JSON bodies, each carrying an outbox <c>position</c>) inside the consumer's own SQLite transaction.</summary>
public delegate Task SnapshotApplier(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct);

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
                if (await ReadPagesAsync(connection, ct).ConfigureAwait(false) is { } pages)
                {
                    await ApplySnapshotAsync(pages, ct).ConfigureAwait(false);
                    return;
                }
            }
            // No runtime listening, no reply in time, or a snapshot that cannot be applied: ask again later.
            catch (Exception error) when (error is not OperationCanceledException) { }
            await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads page 1, then further pages while the latest page's <c>page</c>, <c>size</c> and <c>total</c> say more remain;
    /// a snapshot without them is a single page. Null when any page is not available, so the whole snapshot is read again.
    /// </summary>
    private async Task<IReadOnlyList<byte[]>?> ReadPagesAsync(INatsConnection connection, CancellationToken ct)
    {
        var pages = new List<byte[]>();
        for (var page = 1; ; page++)
        {
            var reply = await connection.RequestAsync<byte[], byte[]>(EventNaming.SnapshotSubject(Source), EventNaming.SnapshotRequest(page), cancellationToken: ct).ConfigureAwait(false);
            if (reply.HasNoResponders || IsWaiting(reply) || reply.Data is not { } body) return null;
            pages.Add(body);
            if (!MorePages(body)) return pages;
        }
    }

    private static bool MorePages(byte[] body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        return root.TryGetProperty("page", out var page) && root.TryGetProperty("size", out var size) && root.TryGetProperty("total", out var total)
            && (long)page.GetInt32() * size.GetInt32() < total.GetInt64();
    }

    private static bool IsWaiting(NatsMsg<byte[]> reply) =>
        reply.Headers?.TryGetValue(EventNaming.SnapshotStatusHeader, out var status) == true && status == EventNaming.SnapshotWaiting;

    /// <summary>Applies a single-page snapshot body with <see cref="Bootstrap"/> and records its position, in one transaction.</summary>
    public Task ApplySnapshotAsync(byte[] body, CancellationToken ct) => ApplySnapshotAsync([body], ct);

    /// <summary>
    /// Applies every page of a snapshot with <see cref="Bootstrap"/> and records the earliest page's position, in one
    /// transaction: events after it are replayed, so anything that changed while the pages were read is applied again.
    /// </summary>
    public async Task ApplySnapshotAsync(IReadOnlyList<byte[]> bodies, CancellationToken ct)
    {
        var bootstrap = Bootstrap ?? throw new InvalidOperationException("This consumer does not bootstrap from a snapshot.");
        var documents = bodies.Select(body => JsonDocument.Parse(body)).ToList();
        try { await ApplyPagesAsync(bootstrap, [.. documents.Select(document => document.RootElement)], ct).ConfigureAwait(false); }
        finally { documents.ForEach(document => document.Dispose()); }
    }

    private async Task ApplyPagesAsync(SnapshotApplier bootstrap, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var position = pages.Min(page => page.GetProperty("position").GetInt64());
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        // Immediate: an applier reads then writes, and must not fail upgrading its lock behind another writer.
        await using var transaction = connection.BeginTransaction(deferred: false);
        await SqliteInbox.EnsureAsync(connection, transaction, ct).ConfigureAwait(false);
        await bootstrap(connection, transaction, pages, ct).ConfigureAwait(false);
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
