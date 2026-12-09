using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Net;

namespace MyShell.EventDelivery;

/// <summary>Whether a widget currently reaches the broker, as its <c>/health</c> reports it.</summary>
public sealed class EventStatus
{
    internal Func<bool>? Probe { get; set; }
    public string State => Probe?.Invoke() == true ? "connected" : "disconnected";
}

/// <summary>
/// Runs a widget's outbox relay and consumers against the broker. Without settings it does nothing: the widget works
/// standalone and its events stay pending. When the broker is unreachable it keeps retrying.
/// </summary>
public sealed class EventDeliveryService(EventSettings? settings, string source, Func<SqliteConnection> open, IReadOnlyList<EventConsumer> consumers, EventStatus status) : BackgroundService
{
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (settings is null) return;
        try
        {
            while (true)
            {
                await using var client = new NatsClient(settings.ToOptions() with { RetryOnInitialConnect = true });
                status.Probe = () => client.Connection.ConnectionState == NatsConnectionState.Open;
                var js = client.CreateJetStreamContext();
                await Task.WhenAll(consumers.Select(c => c.RunAsync(js, stoppingToken)).Append(RelayAsync(js, stoppingToken))).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally { status.Probe = null; }
    }

    private async Task RelayAsync(INatsJSContext js, CancellationToken ct)
    {
        var relay = new OutboxRelay(source, open);
        while (true)
        {
            // A failed pass leaves its rows pending; the next pass resends them in order.
            try { await relay.PublishPendingAsync(js, ct).ConfigureAwait(false); }
            catch (Exception error) when (error is NatsException or NatsJSException or TimeoutException) { }
            await Task.Delay(PollInterval, ct).ConfigureAwait(false);
        }
    }
}
