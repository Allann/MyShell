using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MyShell.Runtime;
using Xunit;

namespace Runtime.Tests;

/// <summary>AC-9: a shared installation names every setting it lacks, and a personal PC is never opened to the network.</summary>
public sealed class SharedOptionsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "myshell-options-" + Guid.NewGuid().ToString("N"));

    private Dictionary<string, string> Shared() => new(SharedWorld.Settings(_folder, "https://keycloak.example.test/realms/myshell")) { ["Shell:Connection"] = "podman" };

    private static readonly Dictionary<string, string> Local = new() { ["Shell:Connection"] = "podman", ["Shell:Token"] = "secret" };

    private static string? Problem(Dictionary<string, string> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings!).Build();
        var options = configuration.GetSection(RuntimeOptions.Section).Get<RuntimeOptions>()!;
        return new RuntimeOptionsValidation(configuration).Validate(null, options).FailureMessage;
    }

    [Fact]
    public void ACompleteSharedConfigurationIsAccepted() => Assert.Null(Problem(Shared()));

    [Theory]
    [InlineData("Shell:ListenAddress")]
    [InlineData("Shell:Port")]
    [InlineData("Shell:Certificate")]
    [InlineData("Shell:Administrator")]
    [InlineData("Shell:Keycloak:Authority")]
    [InlineData("Shell:Keycloak:ClientId")]
    [InlineData("Shell:Keycloak:ClientSecret")]
    public void SharedModeNamesAMissingSetting(string setting)
    {
        var settings = Shared();
        settings.Remove(setting);

        Assert.Contains(setting + " ", Problem(settings));
    }

    [Theory]
    [InlineData("Shell:Origin", "http://shell.myshell.test:8443")]
    [InlineData("Shell:Origin", "https://shell:8443")]
    [InlineData("Shell:Origin", "https://shell.elsewhere.test:8443")]
    [InlineData("Shell:ListenAddress", "somewhere")]
    [InlineData("Shell:Certificate", "missing.pfx")]
    [InlineData("Shell:CertificatePassword", "wrong")]
    [InlineData("Shell:Keycloak:Authority", "http://keycloak.example.test/realms/myshell")]
    [InlineData("Shell:Sessions:IdleLimit", "00:00:00")]
    [InlineData("Shell:Sessions:LongestLimit", "-01:00:00")]
    [InlineData("Shell:Sessions:CheckInterval", "00:00:01")]
    public void SharedModeRefusesASettingThatWouldNotBeSafeOrWork(string setting, string value)
    {
        var settings = Shared();
        settings[setting] = value;

        Assert.NotNull(Problem(settings));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("pem")]
    public void ACertificateMayBeAPemFileWithItsKey(string? password)
    {
        var settings = Shared();
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(settings["Shell:Certificate"], settings["Shell:CertificatePassword"], X509KeyStorageFlags.Exportable);
        using var key = certificate.GetRSAPrivateKey()!;
        var (certificateFile, keyFile) = (Path.Combine(_folder, "shell.crt"), Path.Combine(_folder, "shell.key"));
        File.WriteAllText(certificateFile, certificate.ExportCertificatePem());
        File.WriteAllText(keyFile, password is null ? key.ExportPkcs8PrivateKeyPem()
            : key.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000)));
        settings["Shell:Certificate"] = certificateFile;
        settings["Shell:CertificateKey"] = keyFile;
        settings["Shell:CertificatePassword"] = password ?? "";

        Assert.Null(Problem(settings));
    }

    [Fact]
    public void AllMissingSettingsAreNamedAtOnce()
    {
        var problem = Problem(new() { ["Shell:Mode"] = "Shared", ["Shell:Connection"] = "podman", ["Shell:Origin"] = SharedWorld.ShellOrigin });

        Assert.All(["Shell:ListenAddress", "Shell:Certificate", "Shell:Administrator", "Shell:Keycloak:Authority"], setting => Assert.Contains(setting, problem));
    }

    [Theory]
    [InlineData("Shell:ListenAddress", "0.0.0.0")]
    [InlineData("Shell:ListenAddress", "192.168.1.10")]
    [InlineData("urls", "http://0.0.0.0:5000")]
    [InlineData("urls", "http://localhost:5000;http://*:5001")]
    public void LocalModeRefusesAnAddressOthersCanReach(string setting, string value) =>
        Assert.Contains(setting, Problem(new(Local) { [setting] = value }));

    [Theory]
    [InlineData("Shell:ListenAddress", "127.0.0.1")]
    [InlineData("Shell:ListenAddress", "::1")]
    [InlineData("urls", "http://localhost:5000;http://127.0.0.1:5001")]
    public void LocalModeAcceptsLoopback(string setting, string value) => Assert.Null(Problem(new(Local) { [setting] = value }));

    [Theory]
    [InlineData("192.168.1.20", HttpStatusCode.Forbidden)]
    [InlineData("127.0.0.1", HttpStatusCode.OK)]
    public async Task LocalModeRefusesARequestFromAnotherComputerHoweverItArrived(string address, HttpStatusCode expected)
    {
        await using var world = await IngressWorld.Start();

        Assert.Equal(expected, await world.StatusFrom(IPAddress.Parse(address), IngressWorld.ShellOrigin, "/api/snapshot", IngressWorld.Token));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
