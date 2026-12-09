using MyShell.Runtime.Domain;

namespace MyShell.Runtime;

/// <summary>
/// Keeps the event broker in step with the installations: the plan is derived from every installation not being
/// uninstalled and applied after each change. A broker that cannot be reached never stops a widget installing: the
/// failure is logged and the plan is applied again at the next safety rescan.
/// </summary>
public sealed class EventProvisioning(IEventBroker broker, IBrokerSecrets secrets, Registry registry, ILogger<EventProvisioning> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>True after a failed apply, until one succeeds.</summary>
    public bool Pending { get; private set; }

    /// <summary>The network and credentials a widget declaring events starts with; null for any other widget.</summary>
    public WidgetEventAccess? Access(InstallationRecord installation) =>
        WidgetEventAccess.For(installation.Release.Manifest, secrets.Password(installation.Id), broker.Network);

    public async Task<bool> TryApply(IEnumerable<InstallationRecord> installations, CancellationToken token)
    {
        var plan = BrokerPlan.For(installations.Where(installation => installation.Phase != InstallationPhase.Uninstalling)
            .Select(installation => new BrokerMember(installation.Release.Manifest, secrets.Password(installation.Id))));
        await _gate.WaitAsync(token);
        try
        {
            await broker.Apply(plan, token);
            if (Pending) registry.Log("runtime", "Event broker provisioned");
            Pending = false;
            registry.SetBroker(plan.IsEmpty ? MyShell.WidgetContracts.BrokerProvisioning.None : MyShell.WidgetContracts.BrokerProvisioning.Provisioned);
            return true;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or TimeoutException or UnauthorizedAccessException
            || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            Pending = true;
            registry.SetBroker(MyShell.WidgetContracts.BrokerProvisioning.Pending);
            registry.Log("runtime", "Event broker provisioning failed; retrying at the next rescan: " + error.Message);
            logger.LogWarning(error, "Event broker provisioning failed");
            return false;
        }
        finally { _gate.Release(); }
    }

    public void Dispose() => _gate.Dispose();
}
