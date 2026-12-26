using Microsoft.Data.Sqlite;
using NATS.Client.JetStream;

namespace MyShell.EventDelivery;

/// <summary>
/// Sends a widget's pending outbox rows, in position order, to <c>&lt;source&gt;.&lt;type&gt;</c>. A row is marked sent only
/// after JetStream acknowledges it; the event id is the JetStream message id, so a resend after a crash is stored once.
/// The first failure stops the pass, so later events never overtake an earlier one.
/// </summary>
public sealed class OutboxRelay(string source, Func<SqliteConnection> open)
{
    private const int Batch = 100;

    public async Task<int> PublishPendingAsync(INatsJSContext js, CancellationToken ct)
    {
        await using var connection = open();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await SqliteOutbox.EnsureAsync(connection, null, ct).ConfigureAwait(false);
        var origin = await SqliteOutbox.OriginAsync(connection, null, ct).ConfigureAwait(false);
        var published = 0;
        while (await SqliteOutbox.PendingAsync(connection, Batch, ct).ConfigureAwait(false) is { Count: > 0 } pending)
        {
            foreach (var outbox in pending)
            {
                var ack = await js.PublishAsync(MyShell.WidgetContracts.EventNaming.Subject(source, outbox.Type), CloudEvent.Serialize(outbox, source, origin),
                    opts: new NatsJSPubOpts { MsgId = outbox.Id.ToString() }, cancellationToken: ct).ConfigureAwait(false);
                // A duplicate means JetStream already stored this event (a resend after a crash): it is delivered.
                if (!ack.Duplicate) ack.EnsureSuccess();
                await SqliteOutbox.MarkSentAsync(connection, outbox.Position, ct).ConfigureAwait(false);
                published++;
            }
        }
        return published;
    }
}
