using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace MyShell.Runtime;

/// <summary>The runtime's configuration, bound from the <c>Shell</c> section and validated at start-up.</summary>
public sealed class RuntimeOptions
{
    public const string Section = "Shell";

    /// <summary>The shell's origin. Widget origins are allocated under its domain and port.</summary>
    public string Origin { get; set; } = "https://shell.dev.localhost:7443";
    /// <summary>Session credential the shell presents as a bearer token. Required.</summary>
    public string? Token { get; set; }
    /// <summary>HTTPS loopback port; when unset the host's own URL configuration applies.</summary>
    public int? Port { get; set; }
    /// <summary>Podman connection name. Required: there is no default connection.</summary>
    public string? Connection { get; set; }
    public string Podman { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe");
    public string ApprovedFolder { get; set; } = "artifacts/approved";
    /// <summary>Runtime-owned: the installation catalog and cached releases.</summary>
    public string CacheFolder { get; set; } = "artifacts/cache";
    /// <summary>Names this runtime's containers and image tags; only one runtime should use a prefix.</summary>
    public string ResourcePrefix { get; set; } = "myshell-local";
    public string? StaticFiles { get; set; }
    public bool PrintLaunchUrl { get; set; }

    public Uri ShellOrigin => new(Origin);
    /// <summary>The shell host's parent domain: widget origins are allocated under it, and the session cookie covers it.</summary>
    public string WidgetDomain => ShellOrigin.Host.Contains('.') ? ShellOrigin.Host[(ShellOrigin.Host.IndexOf('.') + 1)..] : ShellOrigin.Host;
}

public sealed partial class RuntimeOptionsValidation : IValidateOptions<RuntimeOptions>
{
    public ValidateOptionsResult Validate(string? name, RuntimeOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Token)) failures.Add("Shell:Token is required.");
        if (string.IsNullOrWhiteSpace(options.Connection)) failures.Add("Shell:Connection is required: name the Podman connection to use.");
        if (!Uri.TryCreate(options.Origin, UriKind.Absolute, out var origin) || origin.Scheme is not ("http" or "https") || origin.AbsolutePath != "/")
            failures.Add("Shell:Origin must be an absolute http or https origin.");
        if (options.Port is < 1 or > 65535) failures.Add("Shell:Port must be between 1 and 65535.");
        if (!Prefix().IsMatch(options.ResourcePrefix ?? "")) failures.Add("Shell:ResourcePrefix must be lowercase letters, digits and hyphens, starting with a letter.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{0,63}$")] private static partial Regex Prefix();
}
