using MyShell.WidgetContracts;

namespace MyShell.Runtime.Domain;

// Ports the runtime depends on. Adapters live in Runtime.Infrastructure; tests use fakes.
// Adapters report failed external operations with InvalidOperationException and unsafe
// or corrupt release content with InvalidDataException.

/// <summary>
/// A container to start from an owned image, publishing its internal port on a loopback host port the runtime chooses.
/// <see cref="Network"/> is set only for widgets that declare events: they join the broker's network.
/// </summary>
public sealed record ContainerSpec(string Name, string Image, int ContainerPort, IReadOnlyDictionary<string, string> Environment, IReadOnlyDictionary<string, string> Labels, string? Network = null);

/// <summary>A container as the container runtime reports it.</summary>
public sealed record ContainerObservation(string Name, bool Running, IReadOnlyDictionary<string, string> Labels);

/// <summary>Labels marking resources this runtime owns. A matching name alone never proves ownership.</summary>
public static class OwnershipLabels
{
    public const string Runtime = "io.myshell.runtime";
    public const string Installation = "io.myshell.installation";

    public static IReadOnlyDictionary<string, string> For(RuntimeIdentity runtime, InstallationId installation) =>
        new Dictionary<string, string> { [Runtime] = runtime.Value, [Installation] = installation.Value };

    public static bool OwnedBy(ContainerObservation container, RuntimeIdentity runtime) =>
        container.Labels.TryGetValue(Runtime, out var owner) && owner == runtime.Value;
}

public interface IContainerRuntime
{
    Task LoadImage(string archive, CancellationToken token);
    Task TagImage(string source, string target, CancellationToken token);
    Task StartContainer(ContainerSpec spec, CancellationToken token);
    /// <summary>The loopback HTTP address published for the container's internal port, for example http://127.0.0.1:41234.</summary>
    Task<string> PublishedAddress(string container, int containerPort, CancellationToken token);
    /// <summary>The named container, or null if it does not exist.</summary>
    Task<ContainerObservation?> Inspect(string container, CancellationToken token);
    /// <summary>Every container, running or stopped, carrying the label with exactly this value.</summary>
    Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token);
    /// <summary>Removes the container if present.</summary>
    Task RemoveContainer(string container, CancellationToken token);
    /// <summary>Removes the image tag if present.</summary>
    Task RemoveImage(string image, CancellationToken token);
}

public interface IWidgetProbe
{
    /// <summary>True only for a successful response; transport failures and timeouts are unhealthy, not errors.</summary>
    Task<bool> IsHealthy(string address, string healthPath, CancellationToken token);
    Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token);
}

public interface IReleaseSource
{
    IReadOnlyList<FolderScan> Scan();
    bool Exists(string folder);
    /// <summary>The release.json text. Rejects linked folders or files.</summary>
    Task<string> ReadDeclaration(string folder, CancellationToken token);
    /// <summary>The image archive path. Rejects a linked archive.</summary>
    string Archive(string folder);
    /// <summary>
    /// Calls <paramref name="changed"/> when something in the approved folder may have changed. Best effort:
    /// notifications can be lost, so a periodic rescan remains the safety net. Dispose to stop watching.
    /// </summary>
    IDisposable Watch(Action changed);
}

public interface IReleaseVerifier
{
    Task<bool> Matches(string archive, string sha256, CancellationToken token);
}

/// <summary>A cached release: its archive path and the declaration stored beside it (null when missing or unreadable).</summary>
public sealed record CachedRelease(string Archive, WidgetRelease? Release);

/// <summary>
/// Runtime-owned copy of each approved release, kept until uninstall. Imports use it so the approved folder
/// cannot change an archive while it is verified, and a missing container can be recreated from it.
/// </summary>
public interface IReleaseCache
{
    /// <summary>Copies the archive and writes the declaration; returns the cached archive path.</summary>
    Task<string> Store(InstallationId installation, string archive, WidgetRelease release, CancellationToken token);
    /// <summary>Null when nothing is cached for the installation.</summary>
    CachedRelease? Find(InstallationId installation);
    void Delete(InstallationId installation);
}

/// <summary>
/// The runtime's event broker. <see cref="Apply"/> starts it when needed and makes it hold exactly the plan's users and
/// durable consumers; streams are created and never deleted, so retained events survive a publisher's reinstall.
/// An empty plan with no broker yet starts nothing.
/// </summary>
public interface IEventBroker
{
    /// <summary>The Podman network that widgets declaring events join.</summary>
    string Network { get; }
    Task Apply(BrokerPlan plan, CancellationToken token);

    /// <summary>
    /// Answers consumers' snapshot requests with <paramref name="read"/>'s body for the named source and requested page
    /// (from 1), or tells them to wait when it returns null, until cancelled. Waits for the broker to run and reconnects when it is lost.
    /// </summary>
    Task ServeSnapshots(Func<string, int, CancellationToken, Task<byte[]?>> read, CancellationToken token);

    /// <summary>
    /// Reports the envelope of each event widgets publish, never its data, until cancelled. Waits for the broker to run
    /// and reconnects when it is lost; events published meanwhile are not seen.
    /// </summary>
    Task WatchEvents(Action<ObservedEvent> observe, CancellationToken token);
}

/// <summary>Broker passwords: one per installation, stable across runtime restarts, never shown to other widgets.</summary>
public interface IBrokerSecrets
{
    string Password(InstallationId installation);
}

/// <summary>The secret by which a widget recognises requests that came through the runtime; different for every installation.</summary>
public interface IIngressSecrets
{
    string For(InstallationId installation);
}
