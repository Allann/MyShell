using System.Security.Cryptography;
using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Release verification by archive SHA-256. Signature verification would be another implementation of the same port.</summary>
public sealed class Sha256ReleaseVerifier : IReleaseVerifier
{
    public async Task<bool> Matches(string archive, string sha256, CancellationToken token)
    {
        await using var stream = File.OpenRead(archive);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}
