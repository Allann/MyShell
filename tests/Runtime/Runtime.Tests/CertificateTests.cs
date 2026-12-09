using System.Security.Cryptography.X509Certificates;
using MyShell.Runtime;
using Xunit;

namespace Runtime.Tests;

public class CertificateTests
{
    [Fact]
    public void ExistingTrustedCertificateIsUsedWithoutChangingPersonalOrTrustStores()
    {
        static string[] Read(StoreName name)
        {
            using var store = new X509Store(name, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            return store.Certificates.Select(c => c.Thumbprint).Order().ToArray();
        }
        var personal = Read(StoreName.My);
        var trusted = Read(StoreName.Root);
        using var certificate = DevelopmentCertificate.Existing();
        Assert.True(certificate.HasPrivateKey);
        Assert.True(certificate.MatchesHostname("shell.dev.localhost"));
        Assert.True(certificate.MatchesHostname("calculator.dev.localhost"));
        using var chain = new X509Chain();
        Assert.True(chain.Build(certificate));
        Assert.Equal(personal, Read(StoreName.My));
        Assert.Equal(trusted, Read(StoreName.Root));
    }
}
