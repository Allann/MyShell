using MyShell.WidgetContracts;

namespace MyShell.Runtime.Domain;

/// <summary>A widget's broker user: it may publish and subscribe only on these subjects.</summary>
public sealed record BrokerUser(string Name, string Password, IReadOnlyList<string> Publish, IReadOnlyList<string> Subscribe);

/// <summary>A publishing widget's stream, named after the widget, holding everything it publishes.</summary>
public sealed record BrokerStream(string Name, IReadOnlyList<string> Subjects);

/// <summary>A consuming widget's durable consumer on a source's stream, named after the consuming widget.</summary>
public sealed record BrokerConsumer(string Stream, string Name, IReadOnlyList<string> FilterSubjects);

/// <summary>An installed widget and the broker password the runtime allocated for it.</summary>
public sealed record BrokerMember(WidgetManifest Manifest, string Password);

/// <summary>
/// Everything the broker must hold for the installed widgets, derived only from their manifests: the runtime knows
/// nothing about widgets in advance. Widgets without events need nothing. A consumer of a widget that is not
/// installed keeps its planned consumer; it is created once the source's stream exists.
/// </summary>
public sealed record BrokerPlan(IReadOnlyList<BrokerUser> Users, IReadOnlyList<BrokerStream> Streams, IReadOnlyList<BrokerConsumer> Consumers)
{
    public bool IsEmpty => Users.Count == 0;

    public static BrokerPlan For(IEnumerable<BrokerMember> members)
    {
        var users = new List<BrokerUser>();
        var streams = new List<BrokerStream>();
        var consumers = new List<BrokerConsumer>();
        foreach (var member in members.Where(m => m.Manifest.Events is not null).OrderBy(m => m.Manifest.Id, StringComparer.Ordinal))
        {
            var id = member.Manifest.Id;
            var events = member.Manifest.Events!;
            var publish = new List<string>();
            if (events.Publishes.Count > 0)
            {
                publish.Add(EventNaming.AllSubjects(id));
                streams.Add(new(id, [EventNaming.AllSubjects(id)]));
            }
            foreach (var subscription in events.Consumes)
            {
                publish.AddRange([
                    $"$JS.API.CONSUMER.INFO.{subscription.From}.{id}",
                    $"$JS.API.CONSUMER.MSG.NEXT.{subscription.From}.{id}",
                    $"$JS.ACK.{subscription.From}.{id}.>",
                    // Asks the runtime for the source's snapshot to bootstrap from.
                    EventNaming.SnapshotSubject(subscription.From)]);
                consumers.Add(new(subscription.From, id, [.. subscription.Types.Select(type => EventNaming.Subject(subscription.From, type))]));
            }
            users.Add(new(id, member.Password, publish, [EventNaming.InboxPrefix(id) + ".>"]));
        }
        return new(users, streams, consumers);
    }
}

/// <summary>How a widget that declares events joins the broker: the runtime's network and its own credentials.</summary>
public sealed record WidgetEventAccess(string Network, IReadOnlyDictionary<string, string> Environment)
{
    /// <summary>Null for a widget without events: it is started exactly as before.</summary>
    public static WidgetEventAccess? For(WidgetManifest manifest, string password, string network) =>
        manifest.Events is null ? null : new(network, new Dictionary<string, string>
        {
            [EventNaming.UrlVariable] = EventNaming.BrokerUrl,
            [EventNaming.UserVariable] = manifest.Id,
            [EventNaming.PasswordVariable] = password,
        });
}
