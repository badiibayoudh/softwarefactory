
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record TechnologyProfile(string Id, string Name, string[] Tools, string[] ResourceClasses,
    string[] McpCapabilities, string[] Documentation, string[] CodingStandards, string Build, string Packaging,
    ValidationCommand[] Commands);

internal sealed record ProjectAutomation(string Technology, string[] Tools, string Build, string Packaging, string[] RecommendedDocumentation);

internal static class TechnologyProfiles
{
    private static readonly string[] Ids = ["python", "dotnet", "godot-android", "node-typescript", "angular", "react", "custom"];

    public static TechnologyProfile Get(string id)
    {
        if (!Ids.Contains(id, StringComparer.Ordinal))
            throw new PlanException("invalid_technology", "Select a version-controlled technology profile.");
        using var file = typeof(TechnologyProfiles).Assembly.GetManifestResourceStream($"Factory.Technology.{id}.json")
            ?? throw new PlanException("technology_profile_missing", "Rebuild the Factory with its version-controlled technology profiles.");
        return JsonSerializer.Deserialize<TechnologyProfile>(file, JsonSerializerOptions.Web)
            ?? throw new PlanException("technology_profile_invalid", "Restore the version-controlled technology profile.");
    }

    public static ValidationSettings Validation(TechnologyProfile template, string policy, int corrections)
    {
        var bootstrap = new ValidationCommand("git-diff-check", "git", ["diff", "--check", "HEAD^", "HEAD"]);
        var additional = policy switch
        {
            "profile" => template.Commands,
            "git-only" when template.Id == "custom" => [],
            "python-syntax" when template.Id == "custom" => Get("python").Commands.Where(g => g.Id == "python-syntax").ToArray(),
            "dotnet-build-test" when template.Id == "custom" => Get("dotnet").Commands,
            "npm-build-test" when template.Id == "custom" => Get("node-typescript").Commands,
            _ => throw new PlanException("invalid_validation_selection", "Use the profile default or select a trusted custom validation preset.")
        };
        return new([bootstrap, .. additional], corrections);
    }

    public static string[] Tools(TechnologyProfile template, ValidationSettings gates) =>
        new[] { "git" }.Concat(template.Tools).Concat(gates.Commands.Select(g => g.Tool)).Distinct(StringComparer.Ordinal).ToArray();

    public static bool ValidMarker(string? marker) => marker is { Length: > 0 and <= 80 } &&
        Regex.IsMatch(marker, @"\A([a-zA-Z0-9_.-]+|\*\.[a-zA-Z0-9.-]+)\z") && marker is not ("." or "..");

    public static bool Applies(ValidationCommand command, string workspace) => command.WhenAny is not { Length: > 0 } ||
        command.WhenAny.Any(pattern => Directory.EnumerateFiles(workspace, pattern, SearchOption.TopDirectoryOnly).Any(path =>
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0));

    public static string? NpmCli()
    {
        foreach (var directory in SearchPath())
        {
            var candidate = Path.Join(directory, "node_modules", "npm", "bin", "npm-cli.js");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static bool Available(string tool) => tool == "npm" ? NpmCli() is not null && Available("node") :
        SearchPath().Any(directory => File.Exists(Path.Join(directory, tool + (OperatingSystem.IsWindows() ? ".exe" : ""))));

    private static IEnumerable<string> SearchPath() => (Env.Get("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(path => path.Trim('"')).Where(Path.IsPathFullyQualified);

    public static async Task<CommandResult> Run(ValidationCommand gate, string workspace, CancellationToken cancellation,
        IReadOnlyDictionary<string, string?> environment)
    {
        var tool = gate.Tool;
        var arguments = gate.Arguments;
        if (tool == "npm")
        {
            tool = "node";
            arguments = [NpmCli() ?? throw new PlanException("npm_unavailable", "Install npm beside Node on the Factory host and retry validation."),
                .. arguments];
        }
        return await ProcessRunner.Run(tool, arguments, workspace, TimeSpan.FromSeconds(gate.TimeoutSeconds), cancellation,
            environment: environment);
    }
}
