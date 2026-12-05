using System.Net;
using Microsoft.Extensions.FileProviders;
using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var port = builder.Configuration.GetValue<int?>("Shell:Port");
        if (port is not null)
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port.Value,
                endpoint => endpoint.UseHttps(DevelopmentCertificate.Existing())));
        builder.Services.AddSingleton<Registry>();
        builder.Services.AddSingleton<IContainerRuntime>(services =>
        {
            var configuration = services.GetRequiredService<IConfiguration>();
            return new PodmanContainerRuntime(new PodmanOptions(
                configuration["Shell:Podman"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"),
                configuration["Shell:Connection"] ?? "myshell-spike"));
        });
        builder.Services.AddSingleton<IWidgetProbe, HttpWidgetProbe>();
        builder.Services.AddSingleton<IReleaseSource>(services => new FolderReleaseSource(services.GetRequiredService<IConfiguration>()["Shell:ApprovedFolder"] ?? "artifacts/approved"));
        builder.Services.AddSingleton<IReleaseVerifier, Sha256ReleaseVerifier>();
        // The cache folder holds the runtime's catalog and its cached releases; both are runtime-owned.
        builder.Services.AddSingleton<IReleaseCache>(services => new FolderReleaseCache(Path.Combine(CacheFolder(services), "releases")));
        builder.Services.AddSingleton<IInstallationCatalog>(services => new SqliteInstallationCatalog(Path.Combine(CacheFolder(services), "runtime.db")));
        builder.Services.AddSingleton(services =>
        {
            var configuration = services.GetRequiredService<IConfiguration>();
            return new AllocationSettings(new Uri(configuration["Shell:Origin"] ?? "https://shell.dev.localhost:7443"), configuration["Shell:ResourcePrefix"] ?? "myshell-local");
        });
        builder.Services.AddSingleton<Containers>();
        builder.Services.AddSingleton(RuntimeLimits.Default);
        builder.Services.AddSingleton<RuntimeAgent>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(RuntimeLoopOptions.Default);
        builder.Services.AddSingleton<RuntimeLoop>();
        builder.Services.AddHostedService<RuntimeAgentService>();
        builder.Services.AddHttpForwarder();
        builder.Services.AddSingleton(_ => new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false }));
        var app = builder.Build();
        var origin = app.Configuration["Shell:Origin"] ?? "https://shell.dev.localhost:7443";
        var token = app.Configuration["Shell:Token"] ?? throw new InvalidOperationException("Shell:Token must be configured.");
        app.Use(async (context, next) =>
        {
            var registry = context.RequestServices.GetRequiredService<Registry>();
            if (await WidgetRouting.TryProxy(context, registry,
                context.RequestServices.GetRequiredService<Containers>(), context.RequestServices.GetRequiredService<IHttpForwarder>(),
                context.RequestServices.GetRequiredService<HttpMessageInvoker>(), origin)) return;
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                if (context.Request.Headers.Authorization != "Bearer " + token)
                { context.Response.StatusCode = 401; return; }
                if (context.Request.Host.Value != new Uri(origin).Authority ||
                    (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers.Origin != origin))
                { context.Response.StatusCode = 403; return; }
            }
            if (!string.Equals(context.Request.Host.Value, new Uri(origin).Authority, StringComparison.OrdinalIgnoreCase))
            { context.Response.StatusCode = 404; return; }
            var shellUri = new Uri(origin);
            var frames = $"{shellUri.Scheme}://*.dev.localhost:{shellUri.Port}";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-src " + frames + "; frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
            await next(context);
        });
        var staticFiles = app.Configuration["Shell:StaticFiles"];
        if (staticFiles is not null)
        {
            var assets = Path.GetFullPath(staticFiles);
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(assets) });
            app.MapGet("/", () => Results.File(Path.Combine(assets, "index.html"), "text/html"));
        }
        app.MapGet("/api/widgets", (Registry registry) => registry.Read().ToContract().Widgets);
        app.MapGet("/api/logs", (Registry registry) => registry.Read().Logs);
        app.MapGet("/api/snapshot", (Registry registry) => registry.Read().ToContract());
        app.MapGet("/api/changes", ChangeStream.Send);
        app.MapPost("/api/widgets/{id}/capabilities/{capability}", (string id, string capability, HttpRequest request, Containers containers, CancellationToken token) =>
            containers.InvokeCapability(id, capability, request, token));
        if (app.Configuration.GetValue<bool>("Shell:PrintLaunchUrl"))
            app.Lifetime.ApplicationStarted.Register(() => Console.WriteLine(
                "MyShell launch URL: " + origin.TrimEnd('/') + "/#token=" + Uri.EscapeDataString(token)));
        app.Run();
    }

    private static string CacheFolder(IServiceProvider services) => services.GetRequiredService<IConfiguration>()["Shell:CacheFolder"] ?? "artifacts/cache";
}
