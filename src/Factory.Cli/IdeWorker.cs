
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Factory;

internal sealed record ExecutionSettings(string Mode = "interactive-ide", int MaxParallelAgents = 1,
    bool RequirePlanApproval = true, bool RequireImplementationApproval = true);
internal sealed record IdeSettings(bool AutoOpenWorkspace = true, bool ReuseWindow = false);
internal sealed record ValidationCommand(string Id, string Tool, string[] Arguments, int TimeoutSeconds = 300, string[]? WhenAny = null);
internal sealed record ValidationSettings(ValidationCommand[] Commands, int MaxCorrections = 1);
internal sealed record WorkerReadiness(bool Ready, string Code, bool VscodeInstalled, bool ClineExtensionInstalled,
    bool ProviderVerified = false);

internal interface IWorker
{
    string Prompt(WorkflowState run, Plan plan, Handoff handoff, string gateway, string feedback);
    WorkerReadiness Check();
    void Open(WorkflowState run);
}

internal sealed class IdeWorker(bool fixture) : IWorker
{
    private const string ExtensionId = "saoudrizwan.claude-dev";

    public WorkerReadiness Check()
    {
        var code = FindEditor() is not null;
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vscode", "extensions");
        var extension = Directory.Exists(directory) && Directory.EnumerateDirectories(directory, ExtensionId + "-*")
            .Any(path => File.Exists(Path.Combine(path, "package.json")));
        return new(code && extension, !code ? "vscode_missing" : !extension ? "cline_extension_missing" : "ide_discovered", code, extension);
    }

    public string Prompt(WorkflowState run, Plan plan, Handoff handoff, string gateway, string feedback)
    {
        var text = new StringBuilder();
        text.AppendLine($"# Implement issue #{run.Issue.Number}: {run.Issue.Title}");
        text.AppendLine().AppendLine($"Issue: {run.Issue.Url}").AppendLine($"Run: {run.Id} · handoff: {handoff.Id}");
        text.AppendLine($"Repository: {run.Profile.Repository} · branch: {handoff.Branch} · base: {run.Profile.BaseCommit}");
        text.AppendLine($"Approved plan SHA-256: {run.PlanDigest}");
        text.AppendLine($"Use the configured OpenAI-compatible Gateway at {gateway} with model {run.Profile.GatewayModel}.");
        text.AppendLine("Work only in the assigned workspace. Stop and ask before changing scope. Leave publication and issue closure to the Factory approval workflow. Keep automatic GitHub issue-closing keywords out of commit messages.");
        text.AppendLine().AppendLine("## Approved objective").AppendLine(plan.Objective);
        foreach (var item in plan.Items)
        {
            text.AppendLine().AppendLine($"### {item.Key} — {item.Title} ({item.Risk} risk)");
            WriteList(text, "Scope and affected files or components", item.Scope);
            WriteList(text, "Acceptance criteria", item.AcceptanceCriteria);
            WriteList(text, "Dependencies", item.Dependencies);
        }
        if (run.Ticket is { } ticket)
        {
            text.AppendLine().AppendLine("## Approved goal and project context").AppendLine(ticket.Context);
            WriteList(text, "Operator visual or manual acceptance", ticket.ManualAcceptance);
        }
        text.AppendLine().AppendLine("## Requirements from the issue").AppendLine(run.Issue.Body);
        WriteList(text, "Project context and architectural constraints", run.Profile.ProjectContext);
        WriteList(text, "Coding standards", run.Profile.CodingStandards);
        WriteList(text, "MCP capabilities to use when applicable", run.Profile.McpCapabilities);
        WriteList(text, $"Validation profile {run.Profile.ValidationProfile}", run.Profile.Validation?.Commands
            .Select(command => $"{command.Id}: {command.Tool} {string.Join(' ', command.Arguments)}" +
                (command.WhenAny is { Length: > 0 } markers ? $" (when present: {string.Join(", ", markers)})" : "")).ToArray());
        if (!string.IsNullOrWhiteSpace(feedback))
            text.AppendLine().AppendLine("## Correction feedback").AppendLine(feedback);
        text.AppendLine().AppendLine("## Deliverables");
        text.AppendLine("Report the changes, acceptance evidence, tests and remaining issues. Ask the operator to review the changes and commit them before submitting the outcome.");
        return text.ToString();
    }

    private static void WriteList(StringBuilder text, string label, string[]? values)
    {
        if (values is not { Length: > 0 }) return;
        text.AppendLine().AppendLine($"**{label}**");
        foreach (var value in values) text.AppendLine($"- {value}");
    }

    public void Open(WorkflowState run)
    {
        if (fixture || run.Profile.Ide?.AutoOpenWorkspace == false) return;
        var path = FindEditor() ?? throw new PlanException("vscode_missing", "Install VS Code or configure FACTORY_VSCODE_EXE.");
        var info = new ProcessStartInfo(path) { UseShellExecute = false };
        if (run.Profile.Ide?.ReuseWindow == true) info.ArgumentList.Add("--reuse-window");
        info.ArgumentList.Add(run.Handoff!.Workspace);
        try { using var process = Process.Start(info); }
        catch (Win32Exception) { throw new PlanException("vscode_launch_failed", "The handoff is ready. Open the workspace manually or reconcile this start."); }
    }

    private static string? FindEditor()
    {
        if (Env.Get("FACTORY_VSCODE_EXE") is { } configured)
            return Path.IsPathFullyQualified(configured) && Path.GetExtension(configured).Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(configured) ? configured : null;
        foreach (var directory in (Env.Get("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var root = directory.Trim('"');
            var executable = Path.Join(root, "Code.exe");
            if (File.Exists(executable)) return executable;
            if (Path.GetFileName(root.TrimEnd('\\', '/')).Equals("bin", StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(root.TrimEnd('\\', '/'));
                executable = Path.Join(parent, "Code.exe");
                if (File.Exists(executable)) return executable;
            }
        }
        return null;
    }
}
