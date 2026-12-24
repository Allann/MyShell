using System.Security.Cryptography.X509Certificates;

namespace MyShell.Runtime;

/// <summary>The certificate a shared installation is configured with.</summary>
public static class SharedCertificate
{
    public static X509Certificate2 Load(RuntimeOptions options)
    {
        if (options.CertificateKey is not { Length: > 0 } key) return X509CertificateLoader.LoadPkcs12FromFile(options.Certificate!, options.CertificatePassword);
        using var pem = options.CertificatePassword is { Length: > 0 } password
            ? X509Certificate2.CreateFromEncryptedPemFile(options.Certificate!, password, key)
            : X509Certificate2.CreateFromPemFile(options.Certificate!, key);
        // Windows serves TLS only with a key it has imported.
        return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), password: null);
    }
}
