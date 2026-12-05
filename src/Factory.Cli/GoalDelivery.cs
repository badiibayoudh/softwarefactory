
using System.Text.Json;

namespace Factory;

internal sealed record MergeObservation(string State, string HeadRefOid, string BaseRefName, MergeIdentity? MergeCommit);
internal sealed record MergeIdentity(string Oid);
internal sealed record OpenIssue(int Number, string Title);
internal sealed record OpenIssueChoice(string Repository, int Number, string Title)
{
    public string Label() => $"{Repository}#{Number} | {Title}";
}

internal sealed class GoalDelivery(LocalSettings settings, GitWorkspace git, bool fixture, string root, CancellationToken cancellation)
{
    private readonly Delivery github = new(settings, git, fixture, cancellation);
    private string FixtureIssues => Path.Combine(root, "fixture-goal-issues.json");

    public static string Marker(string goal, string ticket) => $"<!-- factory-goal:{goal}/{ticket} -->";
    public static string Normalize(string body) => body.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
    public static string Fingerprint(IssueSnapshot issue) => WorkflowStore.Digest(issue.Title + "\n" + Normalize(issue.Body));

    public async Task CheckAccess(RegisteredProject project)
    {
        if (fixture) return;
        var name = await github.Gh("repo", "view", project.Repository, "--json", "nameWithOwner", "--jq", ".nameWithOwner");
        if (!name.Equals(project.Repository, StringComparison.OrdinalIgnoreCase))
            throw new PlanException("github_repository_mismatch", "Verify access to the registered GitHub repository.");
        if (project.RequireIssueClosure)
            await github.CheckIssueClosureTarget(project.Repository, project.BaseBranch);
    }

    public async Task<IssueSnapshot> EnsureIssue(DevelopmentGoal goal, GoalTicket ticket, string bodyPath, bool previousIntent)
    {
        var repository = goal.Project.Repository;
        var marker = Marker(goal.Id, ticket.Key);
        if (fixture)
        {
            var existing = ReadFixtures();
            var found = existing.SingleOrDefault(issue => issue.Url.StartsWith($"https://github.com/{repository}/issues/", StringComparison.Ordinal) &&
                issue.Body.Contains(marker, StringComparison.Ordinal));
            if (found is not null) return found;
            if (previousIntent) throw UnknownIssue();
            var number = existing.Length + 1;
            var created = new IssueSnapshot(number, ticket.Title, File.ReadAllText(bodyPath),
                $"https://github.com/{repository}/issues/{number}", "OPEN");
            GoalStore.SaveFile(FixtureIssues, existing.Append(created).ToArray());
            if (Env.Get("FACTORY_TEST_LOST_ISSUE_REPLY") == ticket.Key) throw UnknownIssue();
            return created;
        }

        // An interrupted write is reconciled by exact marker. Never blindly repeat an ambiguous POST.
        if (previousIntent)
        {
            var foundNumber = await FindMarkedIssue(repository, marker) ?? throw UnknownIssue();
            return await Issue(repository, foundNumber);
        }
        var arguments = new List<string> { "issue", "create", "--repo", repository, "--title", ticket.Title, "--body-file", bodyPath };
        foreach (var label in goal.Project.IssueLabels ?? []) arguments.AddRange(["--label", label]);
        string result;
        try { result = await github.Gh([.. arguments]); }
        catch (PlanException) { throw UnknownIssue(); }
        if (!Uri.TryCreate(result, UriKind.Absolute, out var url) || !int.TryParse(url.Segments.LastOrDefault(), out var issueNumber) ||
            !result.Equals($"https://github.com/{repository}/issues/{issueNumber}", StringComparison.OrdinalIgnoreCase))
            throw UnknownIssue();
        return await Issue(repository, issueNumber);
    }

    public async Task<OpenIssueChoice[]> OpenIssues(string repository)
    {
        const int limit = 20;
        var issues = fixture
            ? ReadFixtures().Where(issue => issue.State == "OPEN" &&
                issue.Url.Equals($"https://github.com/{repository}/issues/{issue.Number}", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(issue => issue.Number).Take(limit).Select(issue => new OpenIssue(issue.Number, issue.Title)).ToArray()
            : JsonSerializer.Deserialize<OpenIssue[]>(await github.Gh("issue", "list", "--repo", repository,
                "--state", "open", "--limit", limit.ToString(), "--json", "number,title"), JsonSerializerOptions.Web)
                ?? throw new PlanException("invalid_issue_list", "GitHub returned an invalid open-issue list.");
        return issues.Where(issue => issue.Number > 0 && !string.IsNullOrWhiteSpace(issue.Title))
            .Select(issue => new OpenIssueChoice(repository, issue.Number,
                new string(issue.Title.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or ',').Take(100).ToArray()).Trim()))
            .ToArray();
    }

    private async Task<int?> FindMarkedIssue(string repository, string marker)
    {
        var ids = await github.Gh("api", "--paginate", $"repos/{repository}/issues?state=all&per_page=100",
            "--jq", $".[] | select(.pull_request == null and ((.body // \"\") | startswith({JsonSerializer.Serialize(marker + "\n")}))) | .number");
        if (ids.Length == 0) return null;
        return int.TryParse(ids, out var number) && number > 0 ? number
            : throw new PlanException("duplicate_goal_issues", "Multiple issues match the durable goal marker. Reconcile them before resuming.");
    }

    public async Task<IssueSnapshot> Issue(string repository, int number, bool allowClosed = true)
    {
        var expected = $"https://github.com/{repository}/issues/{number}";
        var issue = fixture
            ? ReadFixtures().SingleOrDefault(i => i.Number == number && string.Equals(i.Url, expected, StringComparison.OrdinalIgnoreCase))
            : await github.FetchIssue(repository, number);
        return Delivery.ValidateIssue(issue, repository, number, allowClosed);
    }

    public async Task<MergeObservation?> Merge(string repository, PullRequest pullRequest)
    {
        if (!string.Equals(pullRequest.Url, $"https://github.com/{repository}/pull/{pullRequest.Number}", StringComparison.OrdinalIgnoreCase))
            throw new PlanException("pr_identity_changed", "Review the associated pull request in the registered repository.");
        if (fixture)
        {
            var path = Path.Combine(root, $"fixture-merge-{pullRequest.Number}.json");
            return File.Exists(path) ? Plans.Read<MergeObservation>(path, 8 * 1024).Value : null;
        }
        return JsonSerializer.Deserialize<MergeObservation>(await github.Gh("pr", "view", pullRequest.Number.ToString(), "--repo",
            repository, "--json", "state,headRefOid,baseRefName,mergeCommit"), JsonSerializerOptions.Web);
    }

    private IssueSnapshot[] ReadFixtures() => File.Exists(FixtureIssues)
        ? Plans.Read<IssueSnapshot[]>(FixtureIssues, 1024 * 1024).Value : [];

    private static PlanException UnknownIssue() =>
        new("issue_outcome_unknown", "Check GitHub for the saved goal marker. Retry to reconcile a matching issue. If no issue exists, a new reviewed goal is required.");
}
