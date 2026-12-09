using System.Net.Http.Json;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Probes widget containers over loopback HTTP with a short per-request timeout.</summary>
public sealed class HttpWidgetProbe : IWidgetProbe, IDisposable
{
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(1) };

    public async Task<bool> IsHealthy(string address, string healthPath, CancellationToken token)
    {
        try
        {
            using var response = await _http.GetAsync(address + healthPath, token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
    }

    public Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token) =>
        _http.GetFromJsonAsync<WidgetManifest>(address + manifestPath, WidgetContractJson.Options, token);

    public void Dispose() => _http.Dispose();
}
