namespace MyShell.Runtime;

/// <summary>Who the runtime serves.</summary>
public enum RuntimeMode
{
    /// <summary>One person on their own PC, reached only from that PC and signed in by the launch token.</summary>
    Local,
    /// <summary>Many people over the network, signed in through Keycloak.</summary>
    Shared,
}

/// <summary>The runtime as an OpenID Connect client of the shared installation's Keycloak realm.</summary>
public sealed class KeycloakOptions
{
    /// <summary>The realm's address, such as <c>https://login.example.com/realms/myshell</c>.</summary>
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
}

/// <summary>How long a shared installation's sessions last.</summary>
public sealed class SessionOptions
{
    /// <summary>A session ends after this long without activity.</summary>
    public TimeSpan IdleLimit { get; set; } = TimeSpan.FromMinutes(30);
    /// <summary>A session ends this long after sign-in, however active.</summary>
    public TimeSpan LongestLimit { get; set; } = TimeSpan.FromHours(10);
    /// <summary>A disabled account or changed role takes effect within this time.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(5);
}

/// <summary>The runtime's configuration, bound from the <c>Shell</c> section and validated at start-up.</summary>
public sealed class RuntimeOptions
{
    public const string Section = "Shell";

    public RuntimeMode Mode { get; set; } = RuntimeMode.Local;
    public bool IsShared => Mode == RuntimeMode.Shared;

    /// <summary>The shell's origin. Widget origins are allocated under its domain and port.</summary>
    public string Origin { get; set; } = "https://shell.dev.localhost:7443";
    /// <summary>Session credential the shell presents as a bearer token. Required in local mode; never accepted in shared mode.</summary>
    public string? Token { get; set; }
    /// <summary>HTTPS port. Required in shared mode; in local mode the host's own URL configuration applies when unset.</summary>
    public int? Port { get; set; }
    /// <summary>The address to listen on, such as <c>0.0.0.0</c>. Required in shared mode; in local mode only a loopback address is accepted.</summary>
    public string? ListenAddress { get; set; }
    /// <summary>Shared mode: a PFX file, or a PEM file with <see cref="CertificateKey"/>, covering the shell and widget hosts.</summary>
    public string? Certificate { get; set; }
    public string? CertificateKey { get; set; }
    public string? CertificatePassword { get; set; }
    /// <summary>Shared mode: the installing administrator's permanent Keycloak account id.</summary>
    public string? Administrator { get; set; }
    public KeycloakOptions Keycloak { get; set; } = new();
    public SessionOptions Sessions { get; set; } = new();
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
