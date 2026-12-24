using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Runtime.Tests;

/// <summary>A shared installation: the runtime in shared mode, a fake Keycloak, a recording widget and a clock the test moves.</summary>
internal sealed class SharedWorld : IAsyncDisposable
{
    public const string ShellOrigin = "https://shell.myshell.test:8443";
    public const string WidgetOrigin = "https://i0000000000000001.myshell.test:8443";

    private readonly string _folder;

    private SharedWorld(string folder, FakeKeycloak keycloak, IngressWorld runtime, FakeTimeProvider clock) =>
        (_folder, Keycloak, Runtime, Clock) = (folder, keycloak, runtime, clock);

    public FakeKeycloak Keycloak { get; }
    public IngressWorld Runtime { get; }
    public FakeTimeProvider Clock { get; }

    /// <summary>Everything a shared installation must configure, and nothing else.</summary>
    public static Dictionary<string, string> Settings(string folder, string authority) => new()
    {
        ["Shell:Mode"] = "Shared", ["Shell:Origin"] = ShellOrigin, ["Shell:ListenAddress"] = "0.0.0.0", ["Shell:Port"] = "8443",
        ["Shell:Certificate"] = CertificateFor(folder, "*.myshell.test"), ["Shell:CertificatePassword"] = "pfx",
        ["Shell:Administrator"] = "0b1f6e1c-5b0e-4f0e-9d55-9d0c6a5f1a02",
        ["Shell:Keycloak:Authority"] = authority, ["Shell:Keycloak:ClientId"] = FakeKeycloak.ClientId, ["Shell:Keycloak:ClientSecret"] = FakeKeycloak.ClientSecret,
    };

    public static string CertificateFor(string folder, string host)
    {
        Directory.CreateDirectory(folder);
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=MyShell test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, "pfx"));
        return path;
    }

    public static async Task<SharedWorld> Start(ILoggerProvider? logs = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "myshell-shared-" + Guid.NewGuid().ToString("N"));
        var keycloak = await FakeKeycloak.Start();
        // Tokens carry the real time, so the test's clock starts there.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        // A launch token left over in the configuration must make no difference.
        var settings = new Dictionary<string, string>(Settings(folder, keycloak.Authority)) { ["Shell:Token"] = IngressWorld.Token };
        return new(folder, keycloak, await IngressWorld.Start(settings, clock, logs), clock);
    }

    /// <summary>Goes to the sign-in address and returns where the browser is sent, with the cookies it must bring back.</summary>
    public async Task<(Uri Keycloak, string Cookies)> StartSigningIn()
    {
        using var response = await Runtime.Send("GET", ShellOrigin, "/sign-in");
        Xunit.Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return (response.Headers.Location!, string.Join("; ", response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0])));
    }

    /// <summary>Signs in as a browser would; returns the Cookie header to send from then on.</summary>
    public async Task<string> SignIn(FakeKeycloak.Account account)
    {
        var (keycloak, cookies) = await StartSigningIn();
        using var response = await Return(Keycloak.Approve(keycloak, account), cookies);
        Xunit.Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Xunit.Assert.Equal("/", response.Headers.Location!.OriginalString);
        return SessionCookie(response).Split(';')[0];
    }

    /// <summary>Follows Keycloak's redirect back to the runtime.</summary>
    public Task<HttpResponseMessage> Return(string callback, string? cookies) =>
        Runtime.Send("GET", ShellOrigin, new Uri(callback).PathAndQuery, cookies);

    public static string SessionCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("myshell-session=", StringComparison.Ordinal));

    /// <summary>Uses a widget, which counts as activity.</summary>
    public async Task<HttpStatusCode> UseWidget(string session)
    {
        using var response = await Runtime.Send("GET", WidgetOrigin, "/", session);
        return response.StatusCode;
    }

    /// <summary>What an open shell does by itself, which does not count as activity.</summary>
    public async Task<HttpStatusCode> BackgroundUpdate(string session)
    {
        using var widgets = await Runtime.Send("GET", ShellOrigin, "/api/widgets", session);
        using var response = await Runtime.Send("GET", ShellOrigin, "/api/snapshot", session);
        return response.StatusCode;
    }

    /// <summary>Lets time pass, with the runtime checking accounts as often as it does by itself.</summary>
    public async Task Pass(TimeSpan time)
    {
        var sessions = Runtime.Service<MyShell.Runtime.Sessions>();
        for (var end = Clock.GetUtcNow() + time; Clock.GetUtcNow() < end;)
        {
            var step = end - Clock.GetUtcNow();
            Clock.Advance(step < MyShell.Runtime.SessionWatch.Interval ? step : MyShell.Runtime.SessionWatch.Interval);
            await sessions.CheckAsync(CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Runtime.DisposeAsync();
        await Keycloak.DisposeAsync();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
