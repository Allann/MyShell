using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Each installation's ingress secret, derived from one <see cref="RuntimeSecret"/> so an adopted container keeps the secret it was started with.</summary>
public sealed class FileIngressSecrets(string path) : IIngressSecrets
{
    private readonly RuntimeSecret _secret = new(path);

    public string For(InstallationId installation) => _secret.Derive("ingress:" + installation.Value);
}
