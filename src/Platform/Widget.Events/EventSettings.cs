using Microsoft.Extensions.Configuration;
using NATS.Client.Core;

namespace MyShell.EventDelivery;

/// <summary>
/// How a widget reaches the broker, from its <c>Events</c> configuration section (environment <c>Events__Url</c>,
/// <c>Events__User</c>, <c>Events__Password</c>), which the runtime fills at install. No URL means no broker: the widget
/// runs standalone and its events stay pending.
/// </summary>
public sealed record EventSettings(string Url, string User, string Password)
{
    /// <summary>Each widget receives replies only under its own inbox prefix, so it cannot read another widget's replies.</summary>
    public static string InboxPrefixFor(string user) => MyShell.WidgetContracts.EventNaming.InboxPrefix(user);

    public static EventSettings? From(IConfiguration configuration)
    {
        var section = configuration.GetSection("Events");
        return string.IsNullOrWhiteSpace(section["Url"]) ? null : new(section["Url"]!, section["User"] ?? "", section["Password"] ?? "");
    }

    public NatsOpts ToOptions() => new()
    {
        Url = Url,
        Name = User,
        AuthOpts = new NatsAuthOpts { Username = User, Password = Password },
        InboxPrefix = InboxPrefixFor(User),
        ConnectTimeout = TimeSpan.FromSeconds(2),
        RequestTimeout = TimeSpan.FromSeconds(5),
        RetryOnInitialConnect = false,
    };

    // The password never appears in logs or exception messages.
    public override string ToString() => $"EventSettings {{ Url = {Url}, User = {User} }}";
}
