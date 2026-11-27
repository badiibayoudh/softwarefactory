
namespace Factory;

internal sealed class GitWorkspace(bool fixture, CancellationToken cancellation)
{
    private static readonly IReadOnlyDictionary<string, string?> GitEnvironment = new Dictionary<string, string?>
    {
        ["GIT_DIR"] = null, ["GIT_WORK_TREE"] = null, ["GIT_INDEX_FILE"] = null,
        ["GIT_COMMON_DIR"] = null, ["GIT_CONFIG_COUNT"] = null, ["GIT_CONFIG_PARAMETERS"] = null,
        ["GIT_TERMINAL_PROMPT"] = "0", ["GIT_NO_REPLACE_OBJECTS"] = "1"
    };

    public async Task<CommandResult> Git(string repository, params string[] args) =>
        await ProcessRunner.Run("git", ["-c", "core.hooksPath=" + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null"), .. args],
            repository, TimeSpan.FromSeconds(40), cancellation, environment: GitEnvironment);

    public async Task<string> Require(string repository, params string[] args)
    {
        var result = await Git(repository, args);
        if (result.ExitCode != 0 || result.Truncated)
            throw new PlanException("git_operation_failed", $"Git {args[0]} failed. Check the repository, refs and local remote configuration.");
        return result.Output.TrimEnd('\r', '\n');
    }

    public async Task CheckProject(string repository, ProjectProfile profile)
    {
        await CheckOrigin(repository, profile.Repository);
        var verified = await Require(repository, "rev-parse", "--verify", profile.BaseCommit + "^{commit}");
        if (verified != profile.BaseCommit) throw new PlanException("base_mismatch", "Fetch and verify the approved base commit.");
        await Require(repository, "check-ref-format", "refs/heads/" + profile.BaseBranch);
    }

    public async Task<string> ResolveBase(RegisteredProject project)
    {
        var repository = project.LocalPath;
        await CheckOrigin(repository, project.Repository);
        var source = "refs/heads/" + project.BaseBranch;
        await Require(repository, "check-ref-format", source);
        var observed = await Require(repository, "ls-remote", "--exit-code", "--refs", "origin", source);
        var fields = observed.Split('\t');
        if (fields.Length != 2 || fields[1] != source || !Env.IsSha(fields[0]))
            throw new PlanException("invalid_remote_base", "Verify the registered base branch on the trusted GitHub remote.");
        await Require(repository, "fetch", "--no-tags", "--no-write-fetch-head", "origin", source);
        var baseline = await Require(repository, "rev-parse", "--verify", fields[0] + "^{commit}");
        if (baseline != fields[0] || await Require(repository, "ls-remote", "--exit-code", "--refs", "origin", source) != observed)
            throw new PlanException("remote_base_moved", "The registered target branch moved while fetching. Retry the workflow step.");
        return baseline;
    }

    private async Task CheckOrigin(string repository, string github)
    {
        var root = await Require(repository, "rev-parse", "--show-toplevel");
        if (!SamePath(root, repository)) throw new PlanException("workspace_not_root", "Select the trusted repository root.");
        var remote = await Require(repository, "remote", "get-url", "--all", "origin");
        var push = await Require(repository, "remote", "get-url", "--push", "--all", "origin");
        if (!ValidRemote(remote, github) || !ValidRemote(push, github))
            throw new PlanException("origin_mismatch", "Both origin URLs must identify the approved GitHub repository.");
    }

    private bool ValidRemote(string remote, string repository)
    {
        if (fixture && Path.IsPathFullyQualified(remote) && Directory.Exists(remote)) return true;
        return remote.Equals($"https://github.com/{repository}", StringComparison.OrdinalIgnoreCase) ||
            remote.Equals($"https://github.com/{repository}.git", StringComparison.OrdinalIgnoreCase) ||
            remote.Equals($"git@github.com:{repository}.git", StringComparison.OrdinalIgnoreCase) ||
            remote.Equals($"ssh://git@github.com/{repository}.git", StringComparison.OrdinalIgnoreCase);
    }

    public async Task EnsureWorkspace(WorkflowState run, string path, string branch)
    {
        await CheckProject(run.RepositoryPath, run.Profile);
        if (!Directory.Exists(path))
        {
            if ((await Git(run.RepositoryPath, "show-ref", "--verify", "--quiet", $"refs/heads/{branch}")).ExitCode != 1)
                throw new PlanException("branch_conflict", "The Factory branch already exists without the assigned worktree.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await Require(run.RepositoryPath, "worktree", "add", "-b", branch, "--", path, run.Profile.BaseCommit);
        }
        await CheckWorkspace(run, path, branch);
    }

    public async Task CheckWorkspace(WorkflowState run, string path, string branch)
    {
        var file = new DirectoryInfo(path);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new PlanException("workspace_missing", "The assigned worktree is missing or is a link.");
        var root = await Require(path, "rev-parse", "--show-toplevel");
        var common = await Require(path, "rev-parse", "--path-format=absolute", "--git-common-dir");
        var expected = await Require(run.RepositoryPath, "rev-parse", "--path-format=absolute", "--git-common-dir");
        var reference = await Require(path, "symbolic-ref", "HEAD");
        if (!SamePath(root, path) || !SamePath(common, expected) || reference != $"refs/heads/{branch}")
            throw new PlanException("workspace_mismatch", "Restore the assigned Factory worktree and branch before resuming.");
    }

    public async Task<string> Candidate(WorkflowState run, string? candidate)
    {
        var handoff = run.Handoff!;
        await CheckWorkspace(run, handoff.Workspace, handoff.Branch);
        var head = await Require(handoff.Workspace, "rev-parse", "--verify", "HEAD");
        var dirty = await Require(handoff.Workspace, "status", "--porcelain=v1", "--untracked-files=all");
        if (!Env.IsSha(head) || (candidate is not null && head != candidate) || dirty.Length != 0)
            throw new PlanException("candidate_changed", "Commit the reviewed changes and keep the assigned worktree clean.");
        if (head == run.Profile.BaseCommit ||
            (await Git(handoff.Workspace, "merge-base", "--is-ancestor", run.Profile.BaseCommit, head)).ExitCode != 0)
            throw new PlanException("candidate_base_mismatch", "The candidate must add work descended from the approved base commit.");
        return head;
    }

    private static bool SamePath(string x, string y) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(x)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(y)), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
