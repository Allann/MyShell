using System.Text.RegularExpressions;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Domain;

/// <summary>Stable identity of one runtime's resources. Container ownership labels carry it.</summary>
public sealed record RuntimeIdentity(string Value);

/// <summary>Opaque identity of one installation, independent of folder names and widget ids. Also its hostname label.</summary>
public sealed partial record InstallationId(string Value)
{
    /// <summary>"i" plus 16 lowercase hex digits from 8 random bytes.</summary>
    public static InstallationId New(Func<byte[]> randomBytes) => new("i" + Convert.ToHexStringLower(randomBytes()));
    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);
    [GeneratedRegex("^i[0-9a-f]{16}$")] private static partial Regex Pattern();
}

/// <summary>Where a runtime places installations: shell origin (scheme, port, domain) and owned-resource prefix.</summary>
public sealed record AllocationSettings(Uri ShellOrigin, string ResourcePrefix)
{
    /// <summary>The shell host's first label is replaced by the installation id, keeping scheme, domain and port (a default port is omitted).</summary>
    public string Origin(InstallationId id)
    {
        var domain = ShellOrigin.Host[(ShellOrigin.Host.IndexOf('.') + 1)..];
        return new UriBuilder(ShellOrigin.Scheme, id.Value + "." + domain, ShellOrigin.Port).Uri.GetLeftPart(UriPartial.Authority);
    }
    public string Container(InstallationId id) => ResourcePrefix + "-" + id.Value;
    public string OwnedImage(InstallationId id) => "localhost/" + ResourcePrefix + "-" + id.Value + ":installed";
}

public enum InstallationPhase { Installing, Installed, Uninstalling }

/// <summary>
/// Durable operational record of one approved installation: runtime metadata only, never widget or user data.
/// Written before external effects so an interrupted operation can be recovered.
/// </summary>
public sealed record InstallationRecord(
    InstallationId Id, string ReleaseFolder, WidgetRelease Release, string CachedArchive,
    string Origin, string Container, string OwnedImage, InstallationPhase Phase);

/// <summary>
/// An approved release that failed validation or activation, or claimed a widget id another release owns. It stays
/// rejected, across restarts, until its folder is removed: a correction is a new publication.
/// </summary>
public sealed record RejectedRelease(string ReleaseFolder, string WidgetId, string Title, string Version, string? Image, string Error);

public interface IInstallationCatalog
{
    /// <summary>Created on first use and stable across restarts.</summary>
    Task<RuntimeIdentity> RuntimeIdentity(CancellationToken token);
    Task<IReadOnlyList<InstallationRecord>> Installations(CancellationToken token);
    Task Save(InstallationRecord installation, CancellationToken token);
    Task Delete(InstallationId id, CancellationToken token);
    Task<IReadOnlyList<RejectedRelease>> Rejections(CancellationToken token);
    /// <summary>Records the rejection, replacing any earlier one for the same folder.</summary>
    Task Reject(RejectedRelease rejection, CancellationToken token);
    Task ForgetRejection(string releaseFolder, CancellationToken token);
}
