using System.Security.Cryptography;
using System.Text;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// One random secret kept in a file in the runtime-owned cache folder, created on first use. What others need is an HMAC of
/// it for a purpose, so derived values are stable across restarts and need no storage of their own.
/// </summary>
internal sealed class RuntimeSecret(string path)
{
    private readonly byte[] _key = Load(path);

    public string Derive(string purpose) => Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose)));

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
