using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Net;

namespace Event.Widget;

public sealed class EventDelivery(WidgetStore store, IConfiguration configuration, ILogger<EventDelivery> logger, ILoggerFactory logs) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Publish(stoppingToken), Consume(stoppingToken));

    private NatsClient Client() => new(new NatsOpts
    {
        Url = configuration["Broker"] ?? "nats://127.0.0.1:4222", RetryOnInitialConnect = false,
        ConnectTimeout = TimeSpan.FromSeconds(1), RequestTimeout = TimeSpan.FromSeconds(2), LoggerFactory = logs,
        PingInterval = TimeSpan.FromSeconds(1), MaxPingOut = 2, ReconnectWaitMin = TimeSpan.FromMilliseconds(250)
    });

    private async Task Publish(CancellationToken token)
    {
        await using var client = Client();
        var js = client.CreateJetStreamContext();
        while (!token.IsCancellationRequested)
        {
            try
            {
                foreach (var fact in store.Pending())
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(2));
                    var ack = await js.PublishAsync("facts.location", fact,
                        opts: new NatsJSPubOpts { MsgId = fact.Id }, cancellationToken: deadline.Token);
                    ack.EnsureSuccess();
                    store.Published(fact);
                }
            }
            catch (NatsException error) { logger.LogDebug(error, "Outbox remains pending"); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            await Task.Delay(250, token);
        }
    }

    private async Task Consume(CancellationToken token)
    {
        var name = configuration["Consumer"];
        if (string.IsNullOrEmpty(name)) return;
        await using var client = Client();
        var js = client.CreateJetStreamContext();
        while (!token.IsCancellationRequested)
        {
            try
            {
                var consumer = await js.GetConsumerAsync("FACTS", name, token);
                await foreach (var message in consumer.ConsumeAsync<LocationAdded>(
                    opts: new NatsJSConsumeOpts { MaxMsgs = 10, Expires = TimeSpan.FromSeconds(2), IdleHeartbeat = TimeSpan.FromMilliseconds(500) },
                    cancellationToken: token))
                {
                    store.Apply(message.Data!);
                    // Fixture failpoint exposes the commit-before-ack crash window.
                    if (!configuration.GetValue<bool>("PauseBeforeAck")) await message.AckAsync(cancellationToken: token);
                }
            }
            catch (NatsException error) { logger.LogWarning(error, "Consumer will reconnect"); }
            await Task.Delay(250, token);
        }
    }
}
