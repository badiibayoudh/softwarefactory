
using System.Text.Json;
using Factory;

var settings = LocalSettings.Read();
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(args is ["run" or "goal" or "project", ..] ? 2350 : 25));
Console.CancelKeyPress += (_, args) => { args.Cancel = true; cancellation.Cancel(); };

try
{
    switch (args)
    {
        case ["doctor"] or ["doctor", "--allow-test-backend" or "--interactive" or "--unattended"]:
        {
            var mode = args.Length == 1 ? GatewayCheckMode.Interactive : CheckMode(args[1]);
            var checks = await Doctor.CheckAsync(settings, cancellation.Token, includeCline: mode == GatewayCheckMode.Unattended);
            var connection = await GatewayHealth.CheckAsync(settings.Gateway, mode, cancellation.Token);
            var ide = new IdeWorker(false).Check();
            var planning = CheckPlanning(connection);
            var quality = CheckQualityProfile();
            var resources = Resources.Check();
            Write(new { schemaVersion = 1, checks, gateway = connection, ide, planning, quality, resources });
            var workerReady = mode != GatewayCheckMode.Interactive || ide.Ready;
            var gatewayReady = connection.Ready || mode == GatewayCheckMode.Interactive && connection.UnattendedExecutionReady;
            return checks.All(check => check.Ready) && workerReady && gatewayReady ? 0 : 20;
        }
        case ["gateway", "check"] or ["gateway", "check", "--allow-test-backend" or "--interactive" or "--unattended"]:
        {
            var gateway = await GatewayHealth.CheckAsync(settings.Gateway, CheckMode(args.Last()), cancellation.Token);
            Write(new { schemaVersion = 1, gateway });
            return gateway.Ready ? 0 : 20;
        }
        case ["plan", "validate" or "verify-approval"]:
        {
            var plan = Plans.Check(Env.Require("FACTORY_PLAN_PATH"), Env.Require("FACTORY_PROJECT_PROFILE"));
            var verify = args[1] == "verify-approval";
            if (verify && !Plans.Approved(plan.Sha256))
                throw new PlanException("approval_mismatch", "Revalidate and approve the exact plan revision before continuing.");
            if (!verify) Env.Output("sha256", plan.Sha256);
            Write(new { schemaVersion = 1, code = verify ? "approved_revision_verified" : "valid_plan", plan });
            return 0;
        }
        case ["resources", "check"]:
        {
            var resources = Resources.Check();
            Write(new { schemaVersion = 1, resources });
            return resources.Ready ? 0 : 20;
        }
        case ["project", "preview" or "apply" or "refresh" or "refresh-issues" or "list-details"]:
        {
            var projects = new ProjectWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token);
            Write(await projects.Execute(args[1]));
            return 0;
        }
        case ["project", "list"]:
        {
            Write(new GoalWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token).Projects());
            return 0;
        }
        case ["project", "register", var projectPath]:
        {
            Write(await new GoalWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token).Register(projectPath));
            return 0;
        }
        case ["goal", var command, ..] when args.Length is 2 or 3:
        {
            var goals = new GoalWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token);
            Write(await goals.Execute(command, args.Length == 3 ? args[2] : null));
            return 0;
        }
        case ["run", "status"] or ["run", "status", _]:
        {
            var runs = new InteractiveWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token);
            Write(runs.Status(args.Length == 3 ? args[2] : null));
            return 0;
        }
        case ["run", "plan" or "prepare" or "start" or "start-ticket" or "report" or "validate" or "publish" or "sync", ..] when args.Length is 2 or 3:
        {
            var work = new InteractiveWorkflow(settings, Env.Get("FACTORY_TEST_MODE") == "1", cancellation.Token);
            Write(await work.Execute(args[1], args.Length == 3 ? args[2] : null));
            return 0;
        }
        default:
            Write(new { schemaVersion = 1, code = "invalid_command", message =
                "Use factory doctor, gateway check, resources check, plan validate, project register/list, goal status/reconcile, or run status/plan/prepare/start/report/validate/publish." });
            return 2;
    }
}
catch (PlanException error)
{
    Console.Error.WriteLine($"{error.Code}: {error.Message}");
    Write(new { schemaVersion = 1, code = error.Code, message = error.Message });
    return 22;
}
catch (OperationCanceledException)
{
    Write(new { schemaVersion = 1, code = "cancelled", message = "The operation timed out or was cancelled. Check the saved run status before resuming." });
    return 21;
}
catch (JsonException)
{
    Write(new { schemaVersion = 1, code = "invalid_response_or_state", message = "Reconcile the invalid remote response or run artifact before retrying." });
    return 20;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
{
    Write(new { schemaVersion = 1, code = "local_preflight_failed", message = "Check the configured local tools, directories, and permissions.",
        diagnostic = Env.Get("FACTORY_TEST_MODE") == "1" ? ex.ToString() : null });
    return 20;
}

static GatewayCheckMode CheckMode(string option) => option switch
{
    "--interactive" => GatewayCheckMode.Interactive,
    "--allow-test-backend" => GatewayCheckMode.Simulation,
    _ => GatewayCheckMode.Unattended
};

static Check CheckPlanning(GatewayProbe connection)
{
    if (connection.UnattendedExecutionReady) return new("planning", true, "automatic_planning_available");
    if (Env.Get("FACTORY_PLAN_PATH") is not { } plan || Env.Get("FACTORY_PROJECT_PROFILE") is not { } profile)
        return new("planning", false, "operator_plan_required");
    try
    {
        Plans.Check(plan, profile);
        return new("planning", true, "operator_plan_valid");
    }
    catch (Exception ex) when (ex is PlanException or IOException or UnauthorizedAccessException)
    {
        return new("planning", false, "operator_plan_invalid");
    }
}

static Check CheckQualityProfile()
{
    if (Env.Get("FACTORY_PROJECT_PROFILE") is not { } path) return new("quality", false, "project_profile_required");
    ProjectProfile profile;
    try
    {
        profile = Plans.Read<ProjectProfile>(path, 32 * 1024).Value;
        Planning.CheckProfile(profile);
    }
    catch (Exception ex) when (ex is PlanException or IOException or UnauthorizedAccessException)
    {
        return new("quality", false, "quality_profile_invalid");
    }
    var installed = profile.Validation!.Commands.Select(command => command.Tool).Distinct().All(TechnologyProfiles.Available);
    return new("quality", installed, installed ? "quality_profile_ready" : "validation_tool_missing");
}

static void Write<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonSerializerOptions.Web));
