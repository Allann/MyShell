using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MyShell.EventDelivery;

public static class EventDeliveryRegistration
{
    /// <summary>
    /// Adds a widget's event delivery: its outbox relay, its consumers and the <see cref="EventStatus"/> its health reports.
    /// Settings come from the <c>Events</c> configuration section; without them the widget runs standalone.
    /// </summary>
    public static IServiceCollection AddEventDelivery(this IServiceCollection services, string source, Func<IServiceProvider, Func<SqliteConnection>> database,
        Func<IServiceProvider, Func<SqliteConnection>, IReadOnlyList<EventConsumer>>? consumers = null)
    {
        services.AddSingleton<EventStatus>();
        services.AddHostedService(provider =>
        {
            var open = database(provider);
            return new EventDeliveryService(EventSettings.From(provider.GetRequiredService<IConfiguration>()), source, open,
                consumers?.Invoke(provider, open) ?? [], provider.GetRequiredService<EventStatus>());
        });
        return services;
    }
}
