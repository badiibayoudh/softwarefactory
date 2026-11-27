using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record GatewayAuthentication(bool Configured, bool Required, bool SessionRegistration, string Credential)
{
    public bool Ready => Configured && Credential is "admin" or "worker";
}
internal sealed record GatewayClients(bool MultiClient, int MaxSessions, string SessionIsolation, bool ScopedAvailable, bool LegacyAvailable);
internal sealed record BackendAvailability(string State, DateTimeOffset? ObservedAt = null);
internal sealed record TransportCapabilities(bool Programmatic, bool Interactive, bool Unattended, bool Simulated, bool Streaming, bool ToolCalls, string Cancellation, int Concurrency, string ContextLimit);
internal sealed record GatewayTransport(string Id, TransportCapabilities Capabilities, BackendAvailability Availability, bool RequestReady, bool UnattendedReady);
internal sealed record GatewayProbe(string Name, bool Ready, string Code, bool Connected,
    GatewayAuthentication? Authentication = null, GatewayClients? Clients = null, GatewayTransport? Transport = null,
    bool ProgrammaticRequestReady = false, bool ProgrammaticExecutionReady = false)
{
    public bool UnattendedExecutionReady => ProgrammaticExecutionReady;
}

internal enum GatewayCheckMode { Unattended, Simulation, Interactive }

internal static class GatewayHealth
{
    private sealed record Manifest(int SchemaVersion, string Connectivity, GatewayAuthentication Authentication, GatewayClients Clients, GatewayTransport Transport);
    private static readonly JsonSerializerOptions Protocol = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        MaxDepth = 12
    };

    public static async Task<GatewayProbe> CheckAsync(string baseUrl, GatewayCheckMode mode, CancellationToken cancellation)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttp ||
            endpoint.Host is not ("localhost" or "127.0.0.1" or "[::1]") || endpoint.AbsolutePath.TrimEnd('/') != "/v1" ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            return new("gateway", false, "loopback_v1_required", false);

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 16 * 1024
        };
        var connected = false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "/v1/capabilities"));
            var credential = Environment.GetEnvironmentVariable("FACTORY_GATEWAY_TOKEN");
            if (credential is { Length: > 0 } && Regex.IsMatch(credential, @"\A[A-Za-z0-9_-]{1,128}\z"))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);

            using var response = await client.SendAsync(request, cancellation);
            connected = true;
            if (!response.IsSuccessStatusCode) return new("gateway", false, "capabilities_http_error", true);
            var manifest = JsonSerializer.Deserialize<Manifest>(await response.Content.ReadAsStringAsync(cancellation), Protocol);
            if (manifest is not { SchemaVersion: 1, Connectivity: "connected" } ||
                !Regex.IsMatch(manifest.Transport.Id, @"\A[a-z][a-z0-9-]{0,31}\z") ||
                manifest.Transport.Capabilities.Concurrency < 1 ||
                manifest.Authentication.Credential is not ("none" or "admin" or "worker"))
                return new("gateway", false, "invalid_capabilities", true);

            var (authentication, clients, backend) = (manifest.Authentication, manifest.Clients, manifest.Transport);
            var features = backend.Capabilities;
            var isolated = clients.MultiClient && clients.ScopedAvailable && clients.SessionIsolation == "scoped";
            var requests = isolated && authentication.Ready && features.Programmatic && backend.RequestReady;
            var unattended = requests && features.Unattended && !features.Simulated &&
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
                _ when !authentication.Ready => "credential_unverified",
                _ when !isolated => "scoped_clients_unavailable",
                _ when !backend.RequestReady && backend.Availability.State is "connected" or "simulated" or "verified" => "worker_credential_required",
                _ => "backend_not_verified"
            };
            var ready = mode == GatewayCheckMode.Interactive ? interactive : unattended || (mode == GatewayCheckMode.Simulation && simulation);
            return new("gateway", ready, code, true, authentication, clients, backend, requests, unattended);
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
