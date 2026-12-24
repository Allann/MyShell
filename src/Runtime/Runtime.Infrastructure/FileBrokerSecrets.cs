using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// Broker passwords derived from one <see cref="RuntimeSecret"/>: the admin password and each installation's. A reinstall
/// gets a new installation id and so a new password.
/// </summary>
public sealed class FileBrokerSecrets(string path) : IBrokerSecrets
{
    private readonly RuntimeSecret _secret = new(path);

    public string Admin => _secret.Derive("admin");

    public string Password(InstallationId installation) => _secret.Derive("installation:" + installation.Value);
}
