using Microsoft.AspNetCore.Http.Features;
using System.Net;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;

namespace MyShell.Runtime;

/// <summary>Composition of the runtime: services, the ingress slice and the HTTP API.</summary>
public static class RuntimeHost
{
    /// <summary>Validated options and every runtime service: ports, adapters, the agent and its loop.</summary>
    public static WebApplicationBuilder AddRuntime(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        services.AddOptions<RuntimeOptions>().Bind(builder.Configuration.GetSection(RuntimeOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<RuntimeOptions>, RuntimeOptionsValidation>();
        builder.WebHost.ConfigureKestrel((context, kestrel) =>
        {
            var port = context.Configuration.GetValue<int?>(RuntimeOptions.Section + ":Port");
            if (port is >= 1 and <= 65535)
                kestrel.Listen(IPAddress.Loopback, port.Value, endpoint => endpoint.UseHttps(DevelopmentCertificate.Existing()));
        });

        services.AddSingleton<Registry>();
        services.AddSingleton<IContainerRuntime>(provider => new PodmanContainerRuntime(new PodmanOptions(Options(provider).Podman, Options(provider).Connection!)));
        services.AddSingleton<IWidgetProbe, HttpWidgetProbe>();
        services.AddSingleton<IReleaseSource>(provider => new FolderReleaseSource(Options(provider).ApprovedFolder));
        services.AddSingleton<IReleaseVerifier, Sha256ReleaseVerifier>();
        // The cache folder holds the runtime's catalog and its cached releases; both are runtime-owned.
        services.AddSingleton<IReleaseCache>(provider => new FolderReleaseCache(Path.Combine(Options(provider).CacheFolder, "releases")));
        services.AddSingleton<IInstallationCatalog>(provider => new SqliteInstallationCatalog(Path.Combine(Options(provider).CacheFolder, "runtime.db")));
        services.AddSingleton(provider => new AllocationSettings(Options(provider).ShellOrigin, Options(provider).ResourcePrefix));
        services.AddSingleton<Containers>();
        // The broker secret lives beside the catalog: both are runtime-owned.
        services.AddSingleton(provider => new FileBrokerSecrets(Path.Combine(Options(provider).CacheFolder, "broker.secret")));
        services.AddSingleton<IBrokerSecrets>(provider => provider.GetRequiredService<FileBrokerSecrets>());
        services.AddSingleton<IIngressSecrets>(provider => new FileIngressSecrets(Path.Combine(Options(provider).CacheFolder, "ingress.secret")));
        services.AddSingleton<Sessions>();
        services.AddSingleton<IEventBroker>(provider => new PodmanEventBroker(new PodmanOptions(Options(provider).Podman, Options(provider).Connection!),
            Options(provider).ResourcePrefix, provider.GetRequiredService<FileBrokerSecrets>().Admin));
        services.AddSingleton<EventProvisioning>();
        services.AddSingleton(RuntimeLimits.Default);
        services.AddSingleton<RuntimeAgent>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(RuntimeLoopOptions.Default);
        services.AddSingleton<RuntimeLoop>();
        services.AddHostedService<RuntimeAgentService>();
        services.AddHostedService<SnapshotRelay>();
        services.AddHostedService<EventWatch>();
        services.AddHttpForwarder();
        services.AddSingleton(_ => new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false }));
        return builder;
    }

    public static WebApplication UseShellIngress(this WebApplication app)
    {
        app.UseMiddleware<ShellIngress>();
        return app;
    }

    /// <summary>Shell assets (when configured), the authenticated runtime API and the optional launch URL.</summary>
    public static WebApplication MapRuntimeApi(this WebApplication app)
    {
        var options = Options(app.Services);
        if (options.StaticFiles is not null)
        {
            var assets = Path.GetFullPath(options.StaticFiles);
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(assets) });
            app.MapGet("/", () => Results.File(Path.Combine(assets, "index.html"), "text/html"));
        }
        // The ingress has already checked the launch token and the shell origin.
        app.MapPost("/api/session", (HttpContext context, Sessions sessions) =>
        {
            var viewer = context.Features.GetRequiredFeature<Viewer>();
            sessions.Start(context, viewer);
            return Results.Ok(new { viewer.Username });
        });
        app.MapGet("/api/widgets", (Registry registry) => registry.Read().ToContract().Widgets);
        app.MapGet("/api/logs", (Registry registry) => registry.Read().Logs);
        app.MapGet("/api/snapshot", (Registry registry) => registry.Read().ToContract());
        app.MapGet("/api/changes", ChangeStream.Send);
        app.MapPost("/api/widgets/{id}/capabilities/{capability}", (string id, string capability, HttpRequest request, Containers containers, CancellationToken token) =>
            containers.InvokeCapability(id, capability, request, token));
        if (options.PrintLaunchUrl)
            app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine(
                "MyShell launch URL: " + options.Origin.TrimEnd('/') + "/#token=" + Uri.EscapeDataString(options.Token!)));
        return app;
    }

    private static RuntimeOptions Options(IServiceProvider provider) => provider.GetRequiredService<IOptions<RuntimeOptions>>().Value;
}
