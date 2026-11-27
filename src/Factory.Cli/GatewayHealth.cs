using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record GatewayClients(bool MultiClient, int MaxSessions, string SessionIsolation, bool ScopedAvailable, bool LegacyAvailable);
internal sealed record BackendAvailability(string State, DateTimeOffset? ObservedAt = null);
internal sealed record TransportCapabilities(bool Programmatic, bool Interactive, bool Unattended, bool Simulated, bool Streaming, bool ToolCalls, string Cancellation, int Concurrency, string ContextLimit);
internal sealed record GatewayTransport(string Id, TransportCapabilities Capabilities, BackendAvailability Availability, bool RequestReady, bool UnattendedReady);
internal sealed record GatewayProbe(string Name, bool Ready, string Code, bool Connected,
    GatewayClients? Clients = null, GatewayTransport? Transport = null,
    bool ProgrammaticRequestReady = false, bool ProgrammaticExecutionReady = false)
{
    public bool UnattendedExecutionReady => ProgrammaticExecutionReady;
}

internal enum GatewayCheckMode { Unattended, Simulation, Interactive }

internal static class GatewayHealth
{
    private sealed record Manifest(int SchemaVersion, string Connectivity, GatewayClients Clients, GatewayTransport Transport);
    private static readonly JsonSerializerOptions Protocol = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        MaxDepth = 12
    };

    public static Uri? BaseUri(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttp ||
            endpoint.Host is not ("localhost" or "127.0.0.1" or "[::1]") ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            return null;

        var path = endpoint.AbsolutePath.TrimEnd('/');
        if (path == "/v1") return endpoint;
        return path.Split('/') is ["", "sessions", var id, "v1"] && Guid.TryParseExact(id, "D", out _) ? endpoint : null;
    }

    public static async Task<GatewayProbe> CheckAsync(string baseUrl, GatewayCheckMode mode, CancellationToken cancellation)
    {
        if (BaseUri(baseUrl) is not { } endpoint) return new("gateway", false, "loopback_v1_required", false);
        var path = endpoint.AbsolutePath.TrimEnd('/');
        var scoped = path != "/v1";

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 16 * 1024
        };
        var connected = false;
        try
        {
            var capabilities = new Uri(endpoint.GetLeftPart(UriPartial.Authority) + path + "/capabilities");
            using var response = await client.GetAsync(capabilities, cancellation);
            connected = true;
            if (!response.IsSuccessStatusCode)
                return new("gateway", false, scoped && response.StatusCode == HttpStatusCode.NotFound ? "session_not_found" : "capabilities_http_error", true);
            var manifest = JsonSerializer.Deserialize<Manifest>(await response.Content.ReadAsStringAsync(cancellation), Protocol);
            if (manifest is not { SchemaVersion: 1, Connectivity: "connected" } ||
                !Regex.IsMatch(manifest.Transport.Id, @"\A[a-z][a-z0-9-]{0,31}\z") ||
                manifest.Transport.Capabilities.Concurrency < 1)
                return new("gateway", false, "invalid_capabilities", true);

            var (clients, backend) = (manifest.Clients, manifest.Transport);
            var features = backend.Capabilities;
            var isolated = clients.MultiClient && clients.ScopedAvailable && clients.SessionIsolation == "scoped";
            var requests = features.Programmatic && backend.RequestReady;
            var unattended = requests && isolated && features.Unattended && !features.Simulated &&
                backend.UnattendedReady && backend.Availability.State == "verified";
            var interactive = requests && features.Interactive && backend.Availability.State == "connected";
            var simulation = requests && features.Simulated && backend.Availability.State == "simulated";
            var code = mode switch
            {
                GatewayCheckMode.Interactive when interactive => "interactive_ready",
                GatewayCheckMode.Interactive when !features.Interactive => "interactive_unsupported",
                GatewayCheckMode.Simulation when simulation => "simulation_ready",
                _ when unattended => "programmatic_ready",
                _ when features.Interactive && mode != GatewayCheckMode.Interactive => "interactive_only",
                _ when features.Simulated && mode != GatewayCheckMode.Simulation => "simulation_only",
                _ when mode == GatewayCheckMode.Unattended && !isolated => "scoped_clients_unavailable",
                _ when !backend.RequestReady && backend.Availability.State is "connected" or "simulated" or "verified" => "requests_unavailable",
                _ => "backend_not_verified"
            };
            var ready = mode == GatewayCheckMode.Interactive ? interactive : unattended || (mode == GatewayCheckMode.Simulation && simulation);
            return new("gateway", ready, code, true, clients, backend, requests, unattended);
        }
        catch (HttpRequestException)
        {
            return new("gateway", false, "http_unavailable", connected);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new("gateway", false, "health_timeout", connected);
        }
        catch (JsonException)
        {
            return new("gateway", false, "invalid_capabilities", connected);
        }
    }
}
