namespace Event.Widget;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (builder.Configuration.GetValue<int>("GrpcPort") is var grpcPort && grpcPort > 0)
        {
            var httpPort = new Uri((builder.Configuration["urls"] ?? "http://+:8080").Replace("+", "0.0.0.0")).Port;
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.ListenAnyIP(httpPort, endpoint => endpoint.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1);
                options.ListenAnyIP(grpcPort, endpoint => endpoint.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2);
            });
        }
        builder.Services.AddSingleton<WidgetStore>();
        builder.Services.AddGrpc();
        builder.Services.AddHostedService<EventDelivery>();
        var app = builder.Build();
        app.MapGet("/health", () => "ready");
        app.MapGrpcService<WidgetCommandsService>();
        app.MapGet("/state", (WidgetStore store) => store.State());
        app.MapPost("/locations/{id}", async (string id, HttpRequest request, WidgetStore store) =>
        {
            using var reader = new StreamReader(request.Body);
            store.Add(new(id, await reader.ReadToEndAsync()));
            return Results.Accepted();
        });
        app.Run();
    }
}
