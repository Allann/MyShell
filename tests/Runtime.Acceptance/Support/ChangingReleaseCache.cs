using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace Runtime.Acceptance.Support;

/// <summary>A release cache whose stored archive is altered after it is written, as if changed while being cached.</summary>
public sealed class ChangingReleaseCache(IReleaseCache inner) : IReleaseCache
{
    public async Task<string> Store(InstallationId installation, string archive, WidgetRelease release, CancellationToken token)
    {
        var cached = await inner.Store(installation, archive, release, token);
        await File.AppendAllTextAsync(cached, "changed", token);
        return cached;
    }

    public CachedRelease? Find(InstallationId installation) => inner.Find(installation);
    public void Delete(InstallationId installation) => inner.Delete(installation);
}
