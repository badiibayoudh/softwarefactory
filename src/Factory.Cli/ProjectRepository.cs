
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Factory;

internal sealed record RepositoryAccount(string Login, long Id);
internal sealed record ProjectRemote(
    long Id,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("default_branch")] string DefaultBranch,
    [property: JsonPropertyName("private")] bool Private,
    string? Description)
{
    [JsonIgnore]
    public string Url => $"https://github.com/{FullName}";
}

internal sealed class ProjectRepository(LocalSettings settings, GitWorkspace git, WorkflowStore store, bool fixture, CancellationToken cancellation)
{
    private readonly Delivery github = new(settings, git, fixture, cancellation);

    public async Task<RepositoryAccount> Account() => fixture
        ? new("fixture-owner", 1)
        : Parse<RepositoryAccount>(await github.Gh("api", "--hostname", "github.com", "user"));

    public async Task<ProjectRemote?> Inspect(string repository)
    {
        if (fixture)
        {
            var path = FixtureRecord(repository);
            return File.Exists(path) ? Plans.Read<ProjectRemote>(path, 16 * 1024).Value : null;
        }
        var result = await github.GhResult("api", "--hostname", "github.com", $"repos/{repository}");
        if (result.ExitCode != 0)
        {
            if (!result.TimedOut && !result.Truncated && result.Error.Contains("HTTP 404", StringComparison.Ordinal)) return null;
            throw new PlanException("github_repository_unavailable", "Check GitHub authentication, connectivity and repository access.");
        }
        if (result.Truncated) throw new PlanException("github_response_too_large", "GitHub returned an unexpected repository response.");
        var remote = Parse<ProjectRemote>(result.Output);
        if (!remote.FullName.Equals(repository, StringComparison.OrdinalIgnoreCase))
            throw new PlanException("repository_identity_changed", "Use the repository's current canonical GitHub identity.");
        return remote;
    }

    public async Task<ProjectRemote> Create(RegisteredProject project, bool isPrivate, string marker)
    {
        if (fixture)
        {
            var bare = FixtureBare(project.Repository);
            Directory.CreateDirectory(Path.GetDirectoryName(bare)!);
            await git.Require(Path.GetDirectoryName(bare)!, "init", "--bare", "--initial-branch=" + project.BaseBranch, "--", bare);
            var remote = new ProjectRemote(DateTime.UtcNow.Ticks, project.Repository, project.BaseBranch, isPrivate, marker);
            GoalStore.SaveFile(FixtureRecord(project.Repository), remote);
            if (Env.Get("FACTORY_TEST_LOSE_CREATE_REPLY") == "1")
                throw new PlanException("repository_create_unconfirmed", "The repository creation result is uncertain. Retry this approved run to reconcile it.");
            return remote;
        }
        var name = project.Repository.Split('/')[1];
        var response = await github.GhResult("api", "--hostname", "github.com", "--method", "POST", "user/repos",
            "--raw-field", "name=" + name, "--raw-field", "description=" + marker,
            "--field", "private=" + (isPrivate ? "true" : "false"), "--field", "auto_init=false");
        if (response.ExitCode != 0 || response.Truncated)
            throw new PlanException("repository_create_unconfirmed", "GitHub did not confirm repository creation. Retry this approved run to reconcile the same name.");
        return Parse<ProjectRemote>(response.Output);
    }

    public async Task EnsureDefaultBranch(RegisteredProject project)
    {
        if (fixture || (await Inspect(project.Repository))?.DefaultBranch == project.BaseBranch) return;
        await github.Gh("api", "--hostname", "github.com", "--method", "PATCH", $"repos/{project.Repository}",
            "--raw-field", "default_branch=" + project.BaseBranch);
    }

    public string GitUrl(string repository) => fixture ? FixtureBare(repository) : $"https://github.com/{repository}.git";

    public async Task<string[]> Branches(string repository, string directory)
    {
        var result = await git.Require(directory, [.. CredentialArgs(), "ls-remote", "--heads", "--", GitUrl(repository)]);
        return result.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t').Last().TrimEnd('\r')).Where(entry => entry.StartsWith("refs/heads/", StringComparison.Ordinal))
            .Select(entry => entry["refs/heads/".Length..]).Order(StringComparer.Ordinal).ToArray();
    }

    public string[] CredentialArgs() => fixture ? [] : ["-c", "credential.helper=", "-c", "credential.https://github.com.helper=" + CredentialHelper()];

    public async Task ConfigureCredentialHelper(string directory)
    {
        if (!fixture)
        {
            await git.Require(directory, "config", "--local", "--replace-all", "credential.https://github.com.helper", "");
            await git.Require(directory, "config", "--local", "--add", "credential.https://github.com.helper", CredentialHelper());
        }
    }

    private string CredentialHelper()
    {
        var executable = settings.Tools.Single(tool => tool.Id == "gh").Executable.Replace('\\', '/');
        // Git executes this helper through its shell. Only the pinned executable path enters the command.
        return "!'" + executable.Replace("'", "'\\''", StringComparison.Ordinal) + "' auth git-credential";
    }

    private static T Parse<T>(string value) => JsonSerializer.Deserialize<T>(value, JsonSerializerOptions.Web)
        ?? throw new PlanException("github_response_invalid", "GitHub returned an invalid repository response.");

    private string FixtureRecord(string repository) => Path.Combine(store.Root, "project-fixture-remotes", repository.Replace('/', '_') + ".json");
    private string FixtureBare(string repository) => Path.Combine(store.Root, "project-fixture-remotes", repository.Replace('/', '_') + ".git");
}
