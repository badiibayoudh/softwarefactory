
using System.Text.Json;

namespace Factory;

internal static class ProjectSelector
{
    private const string Marker = "enum: [unregistered] # FACTORY_PROJECT_SELECTOR";
    private const string IssueMarker = "enum: [new-goal] # FACTORY_ISSUE_SELECTOR";

    public static string? Source => Env.Get("FACTORY_WORKFLOW_SOURCE") ??
        (Env.Get("FACTORY_DAGU_CONFIG") is { } config && Path.IsPathFullyQualified(config)
            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(config)!, "..", "workflows"))
            : null);

    public static void Refresh(GoalStore registry)
    {
        if (Source is not { } source ||
            Env.Get("FACTORY_DAGU_WORKFLOWS") is not { } destination)
            return;
        if (!Path.IsPathFullyQualified(source) || !Path.IsPathFullyQualified(destination) ||
            string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new PlanException("workflow_directory_invalid", "Set separate absolute source and generated Dagu workflow directories.");
        var projects = registry.Projects().ToArray();
        var keys = projects.Select(project => project.Id).Order(StringComparer.Ordinal).ToArray();
        var values = JsonSerializer.Serialize(keys.Length == 0 ? ["unregistered"] : keys);
        foreach (var name in new[] { "goal-intake.yaml", "configure-project.yaml" })
        {
            var template = File.ReadAllText(Path.Combine(source, name));
            if (!template.Contains(Marker, StringComparison.Ordinal))
                throw new PlanException("project_selector_missing", $"Restore the project-selector marker in the {name} template.");
            var output = template.Replace(Marker, $"enum: {values} # FACTORY_PROJECT_SELECTOR", StringComparison.Ordinal);
            if (name == "goal-intake.yaml" && output.Contains(IssueMarker, StringComparison.Ordinal))
            {
                var repositories = projects.Select(project => project.Repository).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var options = new[] { "new-goal" }.Concat(registry.IssueChoices()
                    .Where(issue => repositories.Contains(issue.Repository)).Select(issue => issue.Label()));
                output = output.Replace(IssueMarker,
                    $"enum: {JsonSerializer.Serialize(options)} # FACTORY_ISSUE_SELECTOR", StringComparison.Ordinal);
            }
            var path = Path.Combine(destination, name);
            if (!File.Exists(path) || File.ReadAllText(path) != output) WorkflowStore.WriteText(path, output);
        }
    }
}
