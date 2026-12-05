
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record RegisteredProject(int SchemaVersion, string Id, string Name, string LocalPath, string Repository,
    string BaseBranch, string ValidationProfile, string[] ResourceClasses, ValidationSettings Validation,
    string GatewayModel = "auto", string PlanningMode = "interactive", string[]? DocumentPaths = null,
    string[]? ProjectContext = null, string[]? CodingStandards = null, string[]? McpCapabilities = null,
    string[]? IssueLabels = null, bool RequireIssueClosure = false, ulong? MinimumAvailablePhysicalMiB = null,
    ProjectAutomation? Automation = null)
{
    public ProjectProfile Profile(string baseline) => new(SchemaVersion, Repository, baseline, ValidationProfile, ResourceClasses,
        BaseBranch, GatewayModel, Validation: Validation, ProjectContext: ProjectContext, CodingStandards: CodingStandards,
        McpCapabilities: McpCapabilities);
}

internal sealed record DevelopmentGoal(string Id, string DaguRunId, RegisteredProject Project, string BaseCommit, string Gateway,
    string Title, string Description, string Constraints, string Acceptance, string Priority, string Mode, string Context,
    string Stage = "planning", int Revision = 0, string? ProposalDigest = null, string? ApprovedDigest = null,
    GoalApproval? Approval = null, GoalTicketState[]? Tickets = null, string? Blocker = null, bool CheckoutDirty = false, IssueSnapshot? SourceIssue = null);

internal sealed record GoalApproval(string ProposalDigest, string[] SelectedKeys, string ReviewNote, DateTimeOffset At);
internal sealed record GoalProposal(int SchemaVersion, string Summary, string Approach, GoalTicket[] Tickets);
internal sealed record GoalTicket(string Key, string Title, string Description, string[] Scope, string[] AcceptanceCriteria,
    string[] Dependencies, int Priority, string Complexity, string Risk, string[]? ManualAcceptance = null)
{
    public PlanItem Item(RegisteredProject project) => new(Key, Title, Scope, AcceptanceCriteria, [],
        project.ValidationProfile, project.ResourceClasses, Risk);
}

internal sealed record GoalTicketState(GoalTicket Ticket, string Stage = "approved", bool IssueIntent = false,
    IssueSnapshot? Issue = null, string? IssueFingerprint = null, string? RunId = null, PullRequest? PullRequest = null,
    string? MergeCommit = null);

internal sealed record TicketManifest(string Id, string GoalId, string TicketKey, string ApprovedProposalDigest,
    string RepositoryPath, string Repository, int IssueNumber, string ProfilePath, string ProfileDigest,
    string PlanPath, string PlanDigest, string Context, string[] ManualAcceptance, bool RequireIssueClosure,
    ulong? MinimumAvailablePhysicalMiB, string IssueFingerprint);

internal sealed partial class GoalStore(WorkflowStore store)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string ProjectDirectory => Path.Combine(store.Root, "projects");
    private string GoalDirectory => Path.Combine(store.Root, "goals");

    [GeneratedRegex(@"\A[a-z][a-z0-9-]{0,39}\z")]
    private static partial Regex KeyPattern();
    public static bool IsKey(string? value) => value is not null && KeyPattern().IsMatch(value);

    public void Register(RegisteredProject project, bool replace = false)
    {
        CheckRegistration(project);
        var path = ProjectPath(project.Id);
        if (File.Exists(path) && !replace)
            throw new PlanException("duplicate_project_id", "Choose another project ID or use Configure Project.");
        WorkflowStore.Write(path, ProjectBytes(project));
    }

    public static void CheckRegistration(RegisteredProject project)
    {
        if (!IsKey(project.Id) || project.Id == "unregistered" || Env.Notes(project.Name, 100).Length == 0 ||
            !Path.IsPathFullyQualified(project.LocalPath) || project.PlanningMode is not ("interactive" or "gateway" or "mock") ||
            project.MinimumAvailablePhysicalMiB is 0 or > 262144 || project.DocumentPaths is { Length: > 16 } ||
            (project.DocumentPaths ?? []).Any(path => string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) ||
                path.Split('/', '\\').Any(part => part is "" or "." or ".." || part.Any(char.IsControl) || part.Contains(':'))) ||
            (project.IssueLabels ?? []).Any(label => Env.Notes(label, 50).Length == 0 || label.IndexOfAny([',', '\n', '\r']) >= 0))
            throw new PlanException("invalid_registered_project", "Use a trusted checkout, project key, policy and repository-relative documentation paths.");
        Planning.CheckProfile(project.Profile(new string('0', 40)));
    }

    public byte[] ProjectBytes(RegisteredProject project) => JsonSerializer.SerializeToUtf8Bytes(project, Json);

    public string? ProjectDigest(string id)
    {
        var path = ProjectPath(id);
        return File.Exists(path) ? WorkflowStore.Digest(File.ReadAllBytes(path)) : null;
    }

    public RegisteredProject? FindProject(string id) => File.Exists(ProjectPath(id)) ? Project(id) : null;

    public RegisteredProject Project(string id) => File.Exists(ProjectPath(id))
        ? Plans.Read<RegisteredProject>(ProjectPath(id), 64 * 1024).Value
        : throw new PlanException("project_not_registered", "Select a registered Factory project.");

    public IEnumerable<RegisteredProject> Projects() => Directory.Exists(ProjectDirectory)
        ? Directory.EnumerateFiles(ProjectDirectory, "*.json").Select(Path.GetFileNameWithoutExtension)
            .OfType<string>().Where(IsKey).Select(Project)
        : [];

    private string IssueChoicesPath => Path.Combine(store.Root, "open-issue-choices.json");
    public OpenIssueChoice[] IssueChoices() => File.Exists(IssueChoicesPath)
        ? Plans.Read<OpenIssueChoice[]>(IssueChoicesPath, 1024 * 1024).Value : [];
    public void SaveIssueChoices(OpenIssueChoice[] choices) => SaveFile(IssueChoicesPath, choices);

    public DevelopmentGoal? Find(string id)
    {
        var file = FilePath(id, "goal.json");
        try { return Plans.Read<DevelopmentGoal>(file, 2 * 1024 * 1024).Value; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public DevelopmentGoal Read(string id) => Find(id)
        ?? throw new PlanException("goal_not_found", "Select a saved Factory goal.");

    public IEnumerable<DevelopmentGoal> Goals() => Directory.Exists(GoalDirectory)
        ? Directory.EnumerateDirectories(GoalDirectory).Select(Path.GetFileName).OfType<string>()
            .Where(Env.IsRunId).Select(Find).OfType<DevelopmentGoal>()
        : [];

    public void Save(DevelopmentGoal goal) => SaveFile(FilePath(goal.Id, "goal.json"), goal);
    public string FilePath(string id, string basename) => Env.IsRunId(id)
        ? Path.Combine(GoalDirectory, id, basename)
        : throw new PlanException("invalid_goal_id", "Use the ID of a saved Factory goal.");

    private string ProjectPath(string id) => IsKey(id) ? Path.Combine(ProjectDirectory, id + ".json")
        : throw new PlanException("invalid_project_id", "Use a registered lowercase project key.");

    public string ManifestPath(string id) => store.RunPath(id, "ticket-manifest.json");
    public TicketManifest? Manifest(string id)
    {
        var path = ManifestPath(id);
        if (!File.Exists(path)) return null;
        var manifest = Plans.Read<TicketManifest>(path, 1024 * 1024).Value;
        var goal = Read(manifest.GoalId);
        if (manifest.Id != id || goal.ApprovedDigest != manifest.ApprovedProposalDigest ||
            goal.Tickets?.Any(t => t.RunId == id && t.Ticket.Key == manifest.TicketKey && t.Issue?.Number == manifest.IssueNumber) != true ||
            manifest.RepositoryPath != goal.Project.LocalPath || manifest.Repository != goal.Project.Repository ||
            WorkflowStore.Digest(File.ReadAllBytes(manifest.ProfilePath)) != manifest.ProfileDigest ||
            WorkflowStore.Digest(File.ReadAllBytes(manifest.PlanPath)) != manifest.PlanDigest)
            throw new PlanException("ticket_manifest_mismatch", "The ticket manifest no longer matches the approved goal and saved artifacts.");
        return manifest;
    }

    public static void SaveFile<T>(string path, T value) => WorkflowStore.Write(path, JsonSerializer.SerializeToUtf8Bytes(value, Json));

    public static void Artifact(string name, string sourcePath)
    {
        if (Env.Get("FACTORY_ARTIFACT_DIR") is { } directory)
        {
            if (!Path.IsPathFullyQualified(directory)) throw new PlanException("invalid_artifact_path", "Dagu must supply its absolute artifact directory.");
            WorkflowStore.Write(Path.Combine(directory, name), File.ReadAllBytes(sourcePath));
        }
    }

    public static GoalTicket[] Order(GoalProposal proposal)
    {
        if (proposal.SchemaVersion != 1 || Env.Notes(proposal.Summary, 4000).Length == 0 ||
            Env.Notes(proposal.Approach, 4000).Length == 0 || proposal.Tickets is not { Length: >= 1 and <= 16 })
            throw new PlanException("invalid_proposal", "Use a schema-version 1 proposal with a summary, approach and 1–16 tickets.");
        var tickets = new Dictionary<string, GoalTicket>(StringComparer.Ordinal);
        foreach (var ticket in proposal.Tickets)
        {
            if (ticket is null || !IsKey(ticket.Key) || !tickets.TryAdd(ticket.Key, ticket) ||
                Env.Notes(ticket.Title, 150).Length == 0 || Env.Notes(ticket.Description, 4000).Length == 0 ||
                ticket.Title.Any(char.IsControl) || ticket.Priority is < 1 or > 5 ||
                ticket.Complexity is not ("small" or "medium" or "large") || ticket.Risk is not ("low" or "medium" or "high") ||
                !ValidList(ticket.Scope) || !ValidList(ticket.AcceptanceCriteria) ||
                (ticket.ManualAcceptance is not null && !ValidList(ticket.ManualAcceptance)) ||
                ticket.Dependencies is null || ticket.Dependencies.Any(dep => !IsKey(dep)) ||
                ticket.Dependencies.Distinct(StringComparer.Ordinal).Count() != ticket.Dependencies.Length)
                throw new PlanException("invalid_proposal_ticket", "Each ticket needs a unique key, title, scope, criteria, and valid dependency, priority, complexity and risk fields.");
        }
        if (tickets.Values.SelectMany(t => t.Dependencies).Any(key => !tickets.ContainsKey(key)))
            throw new PlanException("unknown_dependency", "All dependencies must refer to tickets in the same proposal.");
        var ordered = new List<GoalTicket>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (ordered.Count < tickets.Count)
        {
            var next = tickets.Values.Where(t => !visited.Contains(t.Key) && t.Dependencies.All(visited.Contains))
                .OrderBy(t => t.Priority).ThenBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault()
                ?? throw new PlanException("dependency_cycle", "Resolve circular ticket dependencies before approval.");
            ordered.Add(next);
            visited.Add(next.Key);
        }
        return [.. ordered];
    }

    private static bool ValidList(string[]? values) => values is { Length: >= 1 and <= 16 } &&
        values.All(value => Env.Notes(value, 1000).Length > 0);
}
