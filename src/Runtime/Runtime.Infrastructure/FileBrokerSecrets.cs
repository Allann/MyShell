using System.Security.Cryptography;
using System.Text;
using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// Broker passwords derived from one random runtime secret kept in the runtime-owned cache folder: each installation's
/// password, and the admin password, are an HMAC of that secret. They are stable across restarts and need no storage
/// beside the secret itself; a reinstall gets a new installation id and so a new password.
/// </summary>
public sealed class FileBrokerSecrets : IBrokerSecrets
{
    private readonly byte[] _key;

    public FileBrokerSecrets(string path)
    {
        _key = Load(path);
        Admin = Derive("admin");
    }

    public string Admin { get; }

    public string Password(InstallationId installation) => Derive("installation:" + installation.Value);

    private string Derive(string purpose) => Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose)));

    private static byte[] Load(string path)
    {
        if (File.Exists(path)) return Convert.FromHexString(File.ReadAllText(path).Trim());
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var key = RandomNumberGenerator.GetBytes(32);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temporary, Convert.ToHexString(key));
        try
        {
            // Never replaces a secret another runtime instance wrote first.
            File.Move(temporary, path, overwrite: false);
            return key;
        }
        catch (IOException) when (File.Exists(path))
        {
            File.Delete(temporary);
            return Convert.FromHexString(File.ReadAllText(path).Trim());
        }
    }
}
