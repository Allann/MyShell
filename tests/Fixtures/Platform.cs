using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MyShell.Tests;

/// <summary>A widget as it runs in the platform: only requests from the runtime are believed, and they say who is asking.</summary>
public static class Platform
{
    private const string Secret = "the-ingress-secret-of-this-installation";

    public static WebApplicationFactory<TProgram> InThePlatform<TProgram>(this WebApplicationFactory<TProgram> host, string? administrator = null) where TProgram : class =>
        host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MYSHELL_STANDALONE"] = null, ["MYSHELL_INGRESS_SECRET"] = Secret, ["MYSHELL_ADMINISTRATOR_SUBJECT"] = administrator,
        })));

    /// <summary>A client whose requests the runtime forwards for someone who is signed in.</summary>
    public static HttpClient SignedIn<TProgram>(this WebApplicationFactory<TProgram> platform, string subject, bool platformAdministrator = false, bool localOwner = false, string? username = null, string? email = null) where TProgram : class
    {
        var client = platform.Forwarding("user");
        var headers = client.DefaultRequestHeaders;
        headers.Add("X-MyShell-Subject", subject);
        headers.Add("X-MyShell-Role", platformAdministrator ? "platform-administrator" : "user");
        if (localOwner) headers.Add("X-MyShell-Local-Owner", "true");
        if (username is not null) headers.Add("X-MyShell-Username", Uri.EscapeDataString(username));
        if (email is not null) headers.Add("X-MyShell-Email", Uri.EscapeDataString(email));
        return client;
    }

    /// <summary>A client whose requests are the runtime's own.</summary>
    public static HttpClient AsTheRuntime<TProgram>(this WebApplicationFactory<TProgram> platform) where TProgram : class => platform.Forwarding("runtime");

    private static HttpClient Forwarding<TProgram>(this WebApplicationFactory<TProgram> platform, string caller) where TProgram : class
    {
        var client = platform.CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Ingress", Secret);
        client.DefaultRequestHeaders.Add("X-MyShell-Caller", caller);
        return client;
    }

    /// <summary>Every endpoint that is not a plain read, and how it answers <paramref name="client"/>, so a new one cannot be forgotten.</summary>
    public static async Task<IReadOnlyDictionary<string, HttpStatusCode>> TryEveryChange<TProgram>(this WebApplicationFactory<TProgram> platform, HttpClient client) where TProgram : class
    {
        var answers = new Dictionary<string, HttpStatusCode>();
        foreach (var endpoint in platform.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            foreach (var method in (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Where(m => m is not ("GET" or "HEAD")))
            {
                var path = "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(segment => segment.Parts[0] switch
                {
                    Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content,
                    Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "id" } => Guid.NewGuid().ToString(),
                    _ => "2026-01-01",
                }));
                using var request = new HttpRequestMessage(new(method), path + "?version=1") { Content = JsonContent.Create(new { }) };
                using var response = await client.SendAsync(request);
                answers[method + " " + endpoint.RoutePattern.RawText] = response.StatusCode;
            }
        return answers;
    }
}
