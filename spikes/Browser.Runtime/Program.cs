using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.FileProviders;

namespace Browser.Runtime;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var settings = Environment.GetEnvironmentVariable("MYSHELL_POC_CONFIG");
        if (settings is not null) builder.Configuration.AddJsonFile(settings);
        var certificatePath = builder.Configuration["Poc:Certificate"];
        if (certificatePath is not null)
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback,
                builder.Configuration.GetValue<int>("Poc:Port"), endpoint =>
                    endpoint.UseHttps(X509CertificateLoader.LoadPkcs12FromFile(certificatePath, string.Empty))));
        builder.Services.AddSingleton<WidgetRuntime>();
        builder.Services.AddHttpForwarder();
        builder.Services.AddCors(options => options.AddPolicy("shell", policy => policy
            .WithOrigins(builder.Configuration["Poc:ShellOrigin"] ?? "https://shell.localhost:7443")
            .WithMethods("GET", "POST").WithHeaders("Authorization", "Content-Type")));
        builder.Services.AddSingleton(_ => new HttpMessageInvoker(new SocketsHttpHandler
        {
            UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(2)
        }));
        var app = builder.Build();
        var token = app.Configuration["Poc:Token"] ?? throw new InvalidOperationException("Poc:Token is required.");
        var shellOrigin = app.Configuration["Poc:ShellOrigin"] ?? "https://shell.localhost:7443";
        var runtimeOrigin = app.Configuration["Poc:RuntimeOrigin"] ?? shellOrigin;
        app.UseCors("shell");
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api") &&
                context.Request.Headers.Authorization != "Bearer " + token)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            if (context.Request.Path.StartsWithSegments("/api") &&
                (context.Request.Host.Value != new Uri(runtimeOrigin).Authority ||
                 (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers.Origin != shellOrigin)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next(context);
        });
        app.UseMiddleware<WidgetProxy>();
        var shellPath = app.Configuration["Poc:ShellPath"];
        if (shellPath is not null)
        {
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(shellPath) });
            app.MapGet("/", () => Results.File(Path.Combine(shellPath, "index.html"), "text/html"));
        }
        RuntimeEndpoints.Map(app);
        app.Run();
    }
}
