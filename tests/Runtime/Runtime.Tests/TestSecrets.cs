using MyShell.Runtime.Domain;

namespace Runtime.Tests;

internal sealed class TestSecrets : IIngressSecrets
{
    public string For(InstallationId installation) => "secret-of-" + installation.Value;
}
