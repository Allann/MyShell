using Microsoft.Data.Sqlite;
using NATS.Client.Core;
using NATS.Client.JetStream;

namespace MyShell.EventDelivery;

/// <summary>Applies one received event inside the consumer's own SQLite transaction.</summary>
public delegate Task EventApplier(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct);

/// <summary>
/// Reads a widget's durable consumer (named after the widget) on a source's stream, at least once. Each event is applied
/// and recorded in the inbox in one transaction, then acknowledged: a redelivery after a crash changes nothing. An event
/// that fails to apply is redelivered after <see cref="RetryDelay"/>; one that is not a CloudEvent is set aside.
/// </summary>
public sealed class EventConsumer(string source, string consumer, Func<SqliteConnection> open, EventApplier apply)
{
    public string Source { get; } = source;

    /// <summary>Test seam: runs after the commit and before the acknowledgement, the window a crash can fall into.</summary>
    internal Func<CloudEvent, Task>? BeforeAcknowledge { get; init; }

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    public async Task<bool> ApplyAsync(CloudEvent received, CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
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
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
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
