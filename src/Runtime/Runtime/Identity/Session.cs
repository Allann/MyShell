namespace MyShell.Runtime;

/// <summary>
/// One browser's sign-in. A session signed in through Keycloak has a refresh token and ends by itself; the local owner's
/// lasts until the runtime stops.
/// </summary>
public sealed class Session(string id, Viewer viewer, string? refreshToken, DateTimeOffset now)
{
    private readonly Lock _gate = new();
    private CancellationTokenSource _changed = new();

    public string Id => id;
    public DateTimeOffset StartedAt { get; } = now;
    public DateTimeOffset ActiveAt { get; private set; } = now;
    public DateTimeOffset CheckedAt { get; private set; } = now;
    public string? RefreshToken { get; private set; } = refreshToken;
    public Viewer Viewer { get; private set; } = viewer;

    /// <summary>Cancelled when the session ends or its rights change, so a response that stays open is not left with the old ones.</summary>
    public CancellationToken Changed { get { lock (_gate) return _changed.Token; } }

    public void Used(DateTimeOffset at) => ActiveAt = at;

    public bool IsOver(SessionOptions limits, DateTimeOffset at) =>
        RefreshToken is not null && (at - ActiveAt >= limits.IdleLimit || at - StartedAt >= limits.LongestLimit);

    /// <summary>Records that Keycloak still knows the account, with the rights it has now.</summary>
    public void Renew(AccountCheck account, DateTimeOffset at)
    {
        (RefreshToken, CheckedAt) = (account.RefreshToken, at);
        if (Viewer.PlatformAdministrator == account.PlatformAdministrator) return;
        Viewer = Viewer with { PlatformAdministrator = account.PlatformAdministrator };
        Notify(new CancellationTokenSource());
    }

    public void End() => Notify(null);

    private void Notify(CancellationTokenSource? next)
    {
        CancellationTokenSource changed;
        lock (_gate) (changed, _changed) = (_changed, next ?? _changed);
        changed.Cancel();
    }
}
