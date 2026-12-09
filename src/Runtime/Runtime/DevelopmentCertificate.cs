using System.Security.Cryptography.X509Certificates;

namespace MyShell.Runtime;

public static class DevelopmentCertificate
{
    public static X509Certificate2 Existing()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        foreach (var certificate in store.Certificates.Cast<X509Certificate2>().OrderByDescending(c => c.NotAfter))
        {
            if (!certificate.HasPrivateKey || certificate.FriendlyName != "ASP.NET Core HTTPS development certificate" ||
                !certificate.MatchesHostname("shell.dev.localhost") || !certificate.MatchesHostname("calculator.dev.localhost")) continue;
            using var chain = new X509Chain();
            if (chain.Build(certificate)) return certificate;
        }
        throw new InvalidOperationException("No existing trusted ASP.NET development certificate covers *.dev.localhost. Certificate trust is never modified by MyShell.");
    }
}
