using MyShell.WidgetContracts;

namespace MyShell.Runtime.Domain;

// Ports the runtime depends on. Adapters live in Runtime.Infrastructure; tests use fakes.
// Adapters report failed external operations with InvalidOperationException and unsafe
// or corrupt release content with InvalidDataException.

/// <summary>A container to start from an owned image, publishing its internal port on a loopback host port the runtime chooses.</summary>
public sealed record ContainerSpec(string Name, string Image, int ContainerPort, IReadOnlyDictionary<string, string> Environment);

public interface IContainerRuntime
{
    Task LoadImage(string archive, CancellationToken token);
    Task TagImage(string source, string target, CancellationToken token);
    Task StartContainer(ContainerSpec spec, CancellationToken token);
    /// <summary>The loopback HTTP address published for the container's internal port, for example http://127.0.0.1:41234.</summary>
    Task<string> PublishedAddress(string container, int containerPort, CancellationToken token);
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
}

public interface IReleaseVerifier
{
    Task<bool> Matches(string archive, string sha256, CancellationToken token);
}

public interface IStagedArchive : IDisposable
{
    string Path { get; }
}

/// <summary>Copies an approved archive to runtime-owned storage so it cannot change while it is verified and imported.</summary>
public interface IArtifactStaging
{
    Task<IStagedArchive> Stage(string archive, CancellationToken token);
}
