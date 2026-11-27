using System.Text.Json;

namespace Factory;

internal static class GatewayHealth
{
    public static async Task<Check> CheckAsync(string baseUrl, CancellationToken cancellation)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttp ||
            endpoint.Host is not ("localhost" or "127.0.0.1" or "[::1]") || endpoint.AbsolutePath.TrimEnd('/') != "/v1" ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            return new("gateway", false, "loopback_v1_required");

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 16 * 1024
        };
        try
        {
            using var response = await client.GetAsync(new Uri(endpoint, "/health"), cancellation);
            if (!response.IsSuccessStatusCode) return new("gateway", false, "http_unavailable");
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
            if (body.RootElement.ValueKind != JsonValueKind.Object ||
                !body.RootElement.TryGetProperty("factory", out var factory) || factory.ValueKind != JsonValueKind.Object ||
                !factory.TryGetProperty("transport", out var mode) || mode.ValueKind != JsonValueKind.String ||
                !factory.TryGetProperty("ready", out var ready))
                return new("gateway", false, "factory_transport_required");
            var transport = mode.GetString() is "mock" or "openai" ? mode.GetString() : null;
            if (transport is null || ready.ValueKind != JsonValueKind.True)
                return new("gateway", false, "transport_not_ready", Transport: transport);
            return new("gateway", true, transport == "mock" ? "mock_ready" : "configured_not_live_verified", Transport: transport);
        }
        catch (HttpRequestException)
        {
            return new("gateway", false, "http_unavailable");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new("gateway", false, "health_timeout");
        }
        catch (JsonException)
        {
            return new("gateway", false, "invalid_health_response");
        }
    }
}
