using System.Security.Cryptography.X509Certificates;
using Xunit;

namespace Browser.Runtime.Tests;

public sealed class CertificateTests
{
    [Fact]
    public void ExistingDevelopmentCertificateIsReusedWithoutChangingItsTrust()
    {
        var directory = Path.Combine(WidgetEnvironment.Workspace, "artifacts", "certificate-" + Guid.NewGuid().ToString("N"));
        string thumbprint;
        string exportedPath;
        using (var certificate = DevelopmentHttpsCertificate.ExportExisting(directory, "shell.dev.localhost", "calendar.dev.localhost", "org.dev.localhost"))
        {
            thumbprint = certificate.Thumbprint;
            exportedPath = certificate.PfxPath;
            using var loaded = X509CertificateLoader.LoadPkcs12FromFile(certificate.PfxPath, string.Empty);
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            Assert.True(chain.Build(loaded), string.Join(", ", chain.ChainStatus.Select(status => status.StatusInformation)));
            Assert.True(IsTrusted(thumbprint));
            Assert.True(loaded.HasPrivateKey);
            Assert.True(loaded.MatchesHostname("calendar.dev.localhost"));
        }
        Assert.True(IsTrusted(thumbprint));
        Assert.False(File.Exists(exportedPath));
        using var personal = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        personal.Open(OpenFlags.ReadOnly);
        Assert.True(Assert.Single(personal.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false)).HasPrivateKey);
        Directory.Delete(directory);
    }

    private static bool IsTrusted(string thumbprint)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false).Count != 0;
    }
}
