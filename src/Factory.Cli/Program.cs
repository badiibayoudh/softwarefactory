using System.Text.Json;
using Factory;

var settings = LocalSettings.Read();
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(25));
Console.CancelKeyPress += (_, args) => { args.Cancel = true; cancellation.Cancel(); };

try
{
    switch (args)
    {
        case ["doctor"] or ["doctor", "--allow-test-backend" or "--interactive"]:
            var checks = await Doctor.CheckAsync(settings, cancellation.Token);
            var connection = await GatewayHealth.CheckAsync(settings.Gateway, CheckMode(args.Last()), cancellation.Token);
            Write(new { schemaVersion = 1, checks, gateway = connection });
            return checks.All(check => check.Ready) && connection.Ready ? 0 : 20;
        case ["gateway", "check"] or ["gateway", "check", "--allow-test-backend" or "--interactive"]:
            var gateway = await GatewayHealth.CheckAsync(settings.Gateway, CheckMode(args.Last()), cancellation.Token);
            Write(new { schemaVersion = 1, gateway });
            return gateway.Ready ? 0 : 20;
        case ["plan", "validate" or "verify-approval"]:
            var plan = Plans.Check(Environment.GetEnvironmentVariable("FACTORY_PLAN_PATH") ?? throw new ArgumentException(),
                Environment.GetEnvironmentVariable("FACTORY_PROJECT_PROFILE") ?? throw new ArgumentException());
            var verify = args[1] == "verify-approval";
            if (verify && (!string.Equals(plan.Sha256, Environment.GetEnvironmentVariable("APPROVED_PLAN_SHA256"), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(plan.Sha256, Environment.GetEnvironmentVariable("VALIDATED_PLAN_SHA256"), StringComparison.OrdinalIgnoreCase)))
                throw new PlanException("approval_mismatch", "Revalidate and approve the exact plan revision before continuing.");
            if (!verify && Environment.GetEnvironmentVariable("DAGU_OUTPUT_FILE") is { Length: > 0 } outputFile)
                File.AppendAllText(outputFile, $"sha256={plan.Sha256}\n");
            Write(new { schemaVersion = 1, code = verify ? "approved_revision_verified" : "valid_plan", plan });
            return 0;
        case ["resources", "check"]:
            var resources = Resources.Check();
            Write(new { schemaVersion = 1, resources });
            return resources.Ready ? 0 : 20;
        default:
            Write(new { schemaVersion = 1, code = "invalid_command", message = "Use factory doctor, factory gateway check, factory resources check, or factory plan validate." });
            return 2;
    }
}
catch (PlanException error)
{
    Write(new { schemaVersion = 1, code = error.Code, message = error.Message });
    return 22;
}
catch (OperationCanceledException)
{
    Write(new { schemaVersion = 1, code = "cancelled", message = "The diagnostic timed out or was cancelled." });
    return 21;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
{
    Write(new { schemaVersion = 1, code = "local_preflight_failed", message = "Check the configured local tools, directories, and permissions." });
    return 20;
}

static GatewayCheckMode CheckMode(string option) => option switch
{
    "--interactive" => GatewayCheckMode.Interactive,
    "--allow-test-backend" => GatewayCheckMode.Simulation,
    _ => GatewayCheckMode.Unattended
};

static void Write<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonSerializerOptions.Web));
