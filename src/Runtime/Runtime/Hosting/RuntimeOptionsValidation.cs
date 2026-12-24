using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace MyShell.Runtime;

/// <summary>Refuses to start on settings that are missing, cannot work or would open a personal PC to the network, naming each one.</summary>
public sealed partial class RuntimeOptionsValidation(IConfiguration configuration) : IValidateOptions<RuntimeOptions>
{
    public ValidateOptionsResult Validate(string? name, RuntimeOptions options)
    {
        string[] failures = [.. Common(options), .. options.IsShared ? Shared(options) : Local(options)];
        return failures.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> Common(RuntimeOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Connection)) yield return "Shell:Connection is required: name the Podman connection to use.";
        if (!IsOrigin(options.Origin)) yield return "Shell:Origin must be an absolute http or https origin.";
        if (options.Port is < 1 or > 65535) yield return "Shell:Port must be between 1 and 65535.";
        if (options.ListenAddress is { } address && !IPAddress.TryParse(address, out _)) yield return "Shell:ListenAddress must be an IP address.";
        if (!Prefix().IsMatch(options.ResourcePrefix ?? "")) yield return "Shell:ResourcePrefix must be lowercase letters, digits and hyphens, starting with a letter.";
    }

    private IEnumerable<string> Local(RuntimeOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Token)) yield return "Shell:Token is required.";
        if (IPAddress.TryParse(options.ListenAddress, out var address) && !IPAddress.IsLoopback(address))
            yield return "Shell:ListenAddress must be a loopback address in local mode. Set Shell:Mode to Shared to serve other computers.";
        // With no Shell:Port, the host listens where its own configuration says.
        if (options.Port is null && (configuration["urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Any(url => !IsLoopback(BindingAddress.Parse(url).Host)))
            yield return "urls must name only loopback addresses in local mode. Set Shell:Mode to Shared to serve other computers.";
    }

    private static IEnumerable<string> Shared(RuntimeOptions options)
    {
        (string Setting, string? Value)[] required =
        [
            ("ListenAddress", options.ListenAddress), ("Port", options.Port?.ToString()), ("Certificate", options.Certificate), ("Administrator", options.Administrator),
            ("Keycloak:Authority", options.Keycloak.Authority), ("Keycloak:ClientId", options.Keycloak.ClientId), ("Keycloak:ClientSecret", options.Keycloak.ClientSecret),
        ];
        foreach (var (setting, value) in required)
            if (string.IsNullOrWhiteSpace(value)) yield return $"Shell:{setting} is required in shared mode.";

        // Browsers share the session cookie between the shell and widgets only under a domain of at least two parts.
        if (IsOrigin(options.Origin) && (options.ShellOrigin.Scheme != Uri.UriSchemeHttps || !options.WidgetDomain.Contains('.')))
            yield return "Shell:Origin must be https in shared mode, on a host such as shell.myshell.example.com.";
        else if (CertificateProblem(options) is { } problem) yield return "Shell:Certificate " + problem;

        if (options.Keycloak.Authority is { Length: > 0 } authority && !IsSafeAuthority(authority))
            yield return "Shell:Keycloak:Authority must be an https address; only a Keycloak on this computer may use http.";

        var sessions = options.Sessions;
        if (sessions.IdleLimit <= TimeSpan.Zero) yield return "Shell:Sessions:IdleLimit must be positive.";
        if (sessions.LongestLimit <= TimeSpan.Zero) yield return "Shell:Sessions:LongestLimit must be positive.";
        if (sessions.CheckInterval < SessionWatch.ShortestCheckInterval) yield return $"Shell:Sessions:CheckInterval must be at least {SessionWatch.ShortestCheckInterval}.";
    }

    private static string? CertificateProblem(RuntimeOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Certificate)) return null;
        try
        {
            using var certificate = SharedCertificate.Load(options);
            if (!certificate.HasPrivateKey) return "has no private key.";
            // Every widget has its own host beside the shell's.
            return certificate.MatchesHostname(options.ShellOrigin.Host) && certificate.MatchesHostname("widget." + options.WidgetDomain)
                ? null : $"must cover {options.ShellOrigin.Host} and *.{options.WidgetDomain}.";
        }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return $"could not be read from {options.Certificate}: {error.Message}";
        }
    }

    private static bool IsOrigin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var origin) && (origin.Scheme is "http" or "https") && origin.AbsolutePath == "/";

    private static bool IsSafeAuthority(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var authority) && (authority.Scheme == Uri.UriSchemeHttps || (authority.Scheme == Uri.UriSchemeHttp && authority.IsLoopback));

    private static bool IsLoopback(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    [GeneratedRegex("^[a-z][a-z0-9-]{0,63}$")] private static partial Regex Prefix();
}
