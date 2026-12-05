namespace MyShell.WidgetContracts;

/// <summary>A widget as the runtime reports it to the shell. Which fields are set depends on <see cref="State"/>; the schema states it per state.</summary>
public sealed record WidgetStatus(string Id, string Title, string Version, string? Origin, string State,
    string? Container, string? Image, string ReleasePath, WidgetManifest? Manifest, string? Error);
public sealed record Interaction(DateTimeOffset At, string Id, string Message);
/// <summary>The runtime registry as the shell receives it.</summary>
public sealed record RuntimeSnapshot(IReadOnlyList<WidgetStatus> Widgets, IReadOnlyList<Interaction> Logs, long Revision);
