using MyShell.Runtime.Domain;

namespace Runtime.Acceptance.Support;

public sealed class SimulatedIngressSecrets : IIngressSecrets
{
    public string For(InstallationId installation) => "secret-of-" + installation.Value;
}
