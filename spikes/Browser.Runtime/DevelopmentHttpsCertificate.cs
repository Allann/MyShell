using System.Security.Cryptography.X509Certificates;

namespace Browser.Runtime;

public sealed class DevelopmentHttpsCertificate : IDisposable
{
    public string PfxPath { get; }
    public string Thumbprint { get; }

    private DevelopmentHttpsCertificate(string path, string thumbprint)
    {
        PfxPath = path;
        Thumbprint = thumbprint;
    }

    public static DevelopmentHttpsCertificate ExportExisting(string directory, params string[] hosts)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        using var source = store.Certificates.Cast<X509Certificate2>()
            .Where(certificate => certificate.HasPrivateKey &&
                certificate.FriendlyName == "ASP.NET Core HTTPS development certificate")
            .OrderByDescending(certificate => certificate.NotAfter)
            .FirstOrDefault(certificate => Suitable(certificate, hosts))
            ?? throw new InvalidOperationException("No already-trusted ASP.NET development certificate covers the fixture hosts. Configure one with dotnet dev-certs before running this proof.");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "development.pfx");
        File.WriteAllBytes(path, source.Export(X509ContentType.Pfx, string.Empty));
        return new(path, source.Thumbprint);
    }

    private static bool Suitable(X509Certificate2 certificate, string[] hosts)
    {
        if (!hosts.All(host => certificate.MatchesHostname(host))) return false;
        using var chain = new X509Chain();
        return chain.Build(certificate);
    }

    // Delete only the test's exported copy; the source certificate and trust stay untouched.
    public void Dispose() => File.Delete(PfxPath);
}
