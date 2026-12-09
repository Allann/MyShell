namespace MyShell.WidgetContracts;

/// <summary>A widget as the runtime reports it to the shell. Which fields are set depends on <see cref="State"/>; the schema states it per state.</summary>
public sealed record WidgetStatus(string Id, string Title, string Version, string? Origin, string State,
    string? Container, string? Image, string ReleasePath, WidgetManifest? Manifest, string? Error);
public sealed record Interaction(DateTimeOffset At, string Id, string Message);
/// <summary>An event the runtime saw cross the broker: its envelope only, never its data.</summary>
public sealed record ObservedEvent(DateTimeOffset Time, string Source, string Type, long Sequence, Guid Id);

/// <summary>The runtime's broker provisioning: no widget declares events, every plan applied, or a failed apply awaiting retry.</summary>
public static class BrokerProvisioning
{
    public const string None = "none", Provisioned = "provisioned", Pending = "pending";
}

/// <summary>The runtime registry as the shell receives it, with the broker's provisioning state and the most recent events, oldest first.</summary>
public sealed record RuntimeSnapshot(IReadOnlyList<WidgetStatus> Widgets, IReadOnlyList<Interaction> Logs, long Revision, string Broker, IReadOnlyList<ObservedEvent> Events);
