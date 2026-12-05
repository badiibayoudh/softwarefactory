
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record ProjectChange(string Id, string Source, RegisteredProject Project, string? PreviousDigest,
    RegisteredProject? Previous, long? RemoteId, RepositoryAccount Account, string? Visibility, string? StagingPath,
    string[] Warnings);

internal sealed record ProjectOperation(string PreviewDigest, string Stage = "preview", string? ReviewNote = null,
    bool RemoteIntent = false, long? RepositoryId = null, bool LocalIntent = false, string? CheckoutCommit = null);

internal sealed partial class ProjectWorkflow(LocalSettings settings, bool fixture, CancellationToken cancellation)
{
    private readonly WorkflowStore runs = new(fixture);
    private readonly GitWorkspace git = new(fixture, cancellation);
    private GoalStore Registry => new(runs);
    private ProjectRepository Remote => new(settings, git, runs, fixture, cancellation);
    private const string PreviewFile = "project-change.json";
    private const string OperationFile = "project-operation.json";

    [GeneratedRegex(@"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,38})/[a-zA-Z0-9_.-]{1,100}\z")]
    private static partial Regex RepositoryName();

    public async Task<object> Execute(string command)
    {
        if (command == "list-details") return List();
        using var lease = await runs.Lock(cancellation, goals: true);
        if (command == "refresh-issues") return await RefreshIssues();
        if (command == "refresh") { ProjectSelector.Refresh(Registry); return new { code = "project_selector_current" }; }
        var id = Env.Require("DAG_RUN_ID");
        return command switch
        {
            "preview" => await Preview(id),
            "apply" => await Apply(id),
            _ => throw new PlanException("invalid_project_command", "Choose a supported Factory project action.")
        };
    }

    private async Task<object> Preview(string id)
    {
        var operationPath = runs.RunPath(id, OperationFile);
        if (File.Exists(operationPath))
        {
            var existing = Plans.Read<ProjectOperation>(operationPath, 32 * 1024).Value;
            var saved = ReadChange(id, existing);
            return Present(saved, existing);
        }
        var source = Env.Require("FACTORY_PROJECT_SOURCE");
        if (source is not ("create" or "import" or "local" or "configure"))
            throw new PlanException("invalid_project_source", "Select create, import, or an existing local checkout.");
        var key = Env.Require("FACTORY_PROJECT_ID").Trim();
        if (!GoalStore.IsKey(key) || key == "unregistered")
            throw new PlanException("invalid_project_id", "Use a unique lowercase ID starting with a letter, with up to 40 letters, digits and dashes.");
        var previous = Registry.FindProject(key);
        if (source == "configure" && previous is null)
            throw new PlanException("project_not_registered", "Select a registered project to configure.");
        if (source != "configure" && previous is not null)
            throw new PlanException("duplicate_project_id", "Choose another project ID or use Configure Project.");

        var account = await Remote.Account();
        var repository = previous?.Repository ?? Env.Notes(Env.Get("FACTORY_PROJECT_REPOSITORY"), 140);
        if (repository.Length == 0 && source == "create") repository = $"{account.Login}/{key}";
        if (!RepositoryName().IsMatch(repository) || repository.Split('/')[1] is "." or "..")
            throw new PlanException("invalid_github_repository", "Use an owner/repository name from github.com.");
        if (source == "create" && !repository.Split('/')[0].Equals(account.Login, StringComparison.OrdinalIgnoreCase))
            throw new PlanException("github_owner_mismatch", "Create under the currently authenticated personal account or import an existing repository.");

        var suppliedPath = previous?.LocalPath ?? Env.Get("FACTORY_PROJECT_PATH") ?? "";
        if (suppliedPath.Length == 0 && source == "create")
        {
            var workflowSource = ProjectSelector.Source ?? throw new PlanException("project_path_required", "Enter an absolute local checkout path.");
            suppliedPath = Path.Combine(Directory.GetParent(workflowSource)!.Parent!.FullName, key);
        }
        var path = ProjectPaths.Normalize(suppliedPath, runs.Root);
        var parent = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(parent))
            throw new PlanException("project_parent_missing", "Choose a project path under an existing local directory.");
        if (Registry.Projects().Any(p => p.Id != key &&
            (p.Repository.Equals(repository, StringComparison.OrdinalIgnoreCase) || ProjectPaths.IsInside(path, p.LocalPath) || ProjectPaths.IsInside(p.LocalPath, path))))
            throw new PlanException("project_already_registered", "Use the existing registration for this checkout or GitHub repository.");
        if (source is "create" or "import")
        {
            if (Directory.Exists(path))
                throw new PlanException("checkout_exists", "Choose a new directory or register the existing checkout.");
            var parentGit = await git.Git(parent, "rev-parse", "--is-inside-work-tree");
            if (parentGit.ExitCode == 0)
                throw new PlanException("nested_project_path", "Choose a directory outside an existing Git working tree.");
        }
        else
        {
            if (!Directory.Exists(path)) throw new PlanException("checkout_missing", "Select an existing local Git checkout.");
            await git.CheckOrigin(path, repository);
        }

        var remote = await Remote.Inspect(repository);
        if (source == "create" && remote is not null)
            throw new PlanException("github_repository_exists", "That repository already exists. Use Register Project with the import option.");
        if (source != "create" && remote is null)
            throw new PlanException("github_repository_missing", "Verify the owner/repository name and access for the authenticated GitHub account.");
        repository = remote?.FullName ?? repository;
        var branch = Env.Notes(Env.Get("FACTORY_PROJECT_BRANCH"), 100);
        if (branch.Length == 0) branch = previous?.BaseBranch ?? remote?.DefaultBranch ?? "main";
        if (!(await git.Git(parent, "check-ref-format", "refs/heads/" + branch) is { ExitCode: 0, Truncated: false }) || branch.StartsWith('-'))
            throw new PlanException("invalid_target_branch", "Enter a valid Git branch name.");
        if (remote is not null)
        {
            var branches = await Remote.Branches(repository, parent);
            if (!branches.Contains(branch, StringComparer.Ordinal))
                throw new PlanException("target_branch_missing", $"Choose a branch present on GitHub. Available: {string.Join(", ", branches.Take(12))}.");
        }
        var change = MakeProject(id, source, key, repository, path, branch, previous, remote, account);
        SaveChange(change);
        var operation = new ProjectOperation(WorkflowStore.Digest(File.ReadAllBytes(runs.RunPath(id, PreviewFile))));
        SaveOperation(id, operation);
        return Present(change, operation);
    }

    private ProjectChange MakeProject(string id, string source, string key, string repository, string path, string branch,
        RegisteredProject? previous, ProjectRemote? remote, RepositoryAccount account)
    {
        var name = Env.Notes(Env.Get("FACTORY_PROJECT_NAME"), 100);
        if (name.Length == 0) name = previous?.Name ?? repository.Split('/')[1];
        if (name.Any(char.IsControl)) throw new PlanException("invalid_project_name", "Use a single-line project name.");
        var technology = Env.Get("FACTORY_PROJECT_TECHNOLOGY") ?? "keep";
        var keepTechnology = technology == "keep" && previous is not null;
        var template = TechnologyProfiles.Get(keepTechnology ? previous!.Automation?.Technology ?? "custom" : technology == "keep" ? "custom" : technology);
        var validationPolicy = Env.Get("FACTORY_PROJECT_VALIDATION") ?? "keep";
        var corrections = Env.Get("FACTORY_PROJECT_CORRECTIONS") is { } count
            ? ParseNumber(count, 0, 3, "correction budget") : previous?.Validation.MaxCorrections ?? 1;
        var validation = keepTechnology && validationPolicy == "keep"
            ? previous!.Validation with { MaxCorrections = corrections }
            : TechnologyProfiles.Validation(template, validationPolicy == "keep" ? "profile" : validationPolicy, corrections);
        var automation = new ProjectAutomation(template.Id, TechnologyProfiles.Tools(template, validation), template.Build,
            template.Packaging, template.Documentation);
        var docs = Values("FACTORY_PROJECT_DOCUMENTS", previous?.DocumentPaths ?? (source == "create" ? ["README.md"] : []), 16, 120);
        if (source == "create" && docs.Any(doc => doc != "README.md"))
            throw new PlanException("bootstrap_document_missing", "Use README.md for a new repository. Add other documentation paths after scaffolding.");
        var profileMcp = keepTechnology ? previous!.McpCapabilities ?? [] : template.McpCapabilities;
        var mcp = Env.Get("FACTORY_PROJECT_MCP_POLICY") switch
        {
            null or "keep" => profileMcp,
            "recommended" => template.McpCapabilities,
            "none" => [],
            "custom" => Values("FACTORY_PROJECT_MCP", [], 3, 20),
            _ => throw new PlanException("invalid_mcp_policy", "Choose a supported MCP selection mode.")
        };
        if (mcp.Any(name => name is not ("Godot" or "Mobile" or "Context7")))
            throw new PlanException("invalid_mcp_selection", "Choose Godot, Mobile or Context7. Verify the selected servers in your Cline profile.");
        var resources = Values("FACTORY_PROJECT_RESOURCES", keepTechnology ? previous!.ResourceClasses : template.ResourceClasses, 16, 64);
        if (resources.Any(resource => !Regex.IsMatch(resource, @"\A[a-z0-9][a-z0-9-]{0,63}\z")))
            throw new PlanException("invalid_resource_class", "Enter lowercase resource classes separated by newlines or commas.");
        var standards = Values("FACTORY_PROJECT_STANDARDS", keepTechnology ? previous!.CodingStandards ?? [] : template.CodingStandards, 16, 300,
            splitCommas: false);
        var memory = Env.Get("FACTORY_PROJECT_MEMORY") switch
        {
            null or "keep" => previous?.MinimumAvailablePhysicalMiB,
            "0" => null,
            var minimum => (ulong)ParseNumber(minimum, 1, 262144, "memory floor in MiB")
        };
        var close = Env.Get("FACTORY_PROJECT_CLOSURE") switch
        {
            null or "keep" => previous?.RequireIssueClosure ?? true,
            "require" => true,
            "reference" => false,
            _ => throw new PlanException("invalid_closure_policy", "Choose require or reference issue closure.")
        };
        if (close && remote is not null && remote.DefaultBranch != branch)
            throw new PlanException("issue_closure_requires_default_branch", "Choose the default branch or reference-only issue policy.");
        var project = new RegisteredProject(1, key, name, path, repository, branch,
            keepTechnology && validationPolicy == "keep" ? previous!.ValidationProfile : template.Id,
            resources, validation, previous?.GatewayModel ?? "auto", previous?.PlanningMode ?? "interactive", docs,
            previous?.ProjectContext, standards, mcp, previous?.IssueLabels, close, memory, automation);
        GoalStore.CheckRegistration(project);
        var visibility = source == "create" ? Env.Get("FACTORY_PROJECT_VISIBILITY") ?? "private" : null;
        if (visibility is not (null or "private" or "public"))
            throw new PlanException("invalid_visibility", "Select private or public visibility.");
        string? staging = source is "create" or "import" ? path + ".factory-" + WorkflowStore.Digest(id)[..12] : null;
        if (staging is not null)
        {
            ProjectPaths.CheckLinks(staging);
            if (Directory.Exists(staging))
                throw new PlanException("project_staging_exists", "A staging directory already exists. Inspect it before starting a new run.");
        }
        return new(id, source, project, previous is null ? null : Registry.ProjectDigest(key), previous, remote?.Id, account,
            visibility, staging, Warnings(project).ToArray());
    }

    private async Task<object> Apply(string id)
    {
        var operation = Plans.Read<ProjectOperation>(runs.RunPath(id, OperationFile), 32 * 1024).Value;
        var change = ReadChange(id, operation);
        if (Env.Get("FACTORY_PROJECT_APPROVED_PREVIEW") != operation.PreviewDigest)
            throw new PlanException("project_preview_mismatch", "Approve the exact saved preview in its original Dagu run.");
        var decision = Env.Require("FACTORY_PROJECT_DECISION");
        var note = Env.Notes(Env.Get("FACTORY_PROJECT_REVIEW_NOTE"), 2000);
        if (note.Length == 0 || decision is not ("approve" or "cancel") ||
            (operation.ReviewNote is not null && operation.ReviewNote != note))
            throw new PlanException("project_approval_invalid", "Provide the original Dagu decision and review note.");
        if (decision == "cancel")
        {
            if (operation.Stage is not ("preview" or "cancelled"))
                throw new PlanException("project_already_started", "The approved operation has already started. Inspect its saved results.");
            SaveOperation(id, operation with { Stage = "cancelled", ReviewNote = note });
            return new { change.Id, stage = "cancelled" };
        }
        if (operation.Stage == "cancelled")
            throw new PlanException("project_cancelled", "Start a new preview to review a cancelled project operation.");
        var project = change.Project;
        var expected = WorkflowStore.Digest(Registry.ProjectBytes(project));
        var actual = Registry.ProjectDigest(project.Id);
        if (operation.Stage is "ready" or "registry_pending")
        {
            if (actual == expected) return Finish(change, operation);
            if (operation.Stage == "ready")
                throw new PlanException("project_changed_since_registration", "This registration has since changed. Inspect the current registry.");
        }
        if (actual != change.PreviousDigest)
            throw new PlanException("project_changed_since_preview", "The registry changed. Review a new preview before continuing.");

        if (!fixture && (await Remote.Account()).Id != change.Account.Id)
            throw new PlanException("github_account_changed", "Restore the account that was shown in the approved preview.");
        ProjectPaths.CheckLinks(project.LocalPath);
        if (change.StagingPath is { } staging) ProjectPaths.CheckLinks(staging);
        if (operation.Stage == "preview")
        {
            operation = operation with { Stage = "approved", ReviewNote = note };
            SaveOperation(id, operation);
        }
        VerifyUnique(project);
        if (change.Source == "create")
        {
            operation = await EnsureRemote(change, operation);
            operation = await EnsureCheckout(change, operation);
            await Remote.EnsureDefaultBranch(project);
        }
        else
        {
            var remote = await Remote.Inspect(project.Repository);
            if (remote?.Id != change.RemoteId)
                throw new PlanException("repository_identity_changed", "The GitHub repository changed after approval. Review a new preview.");
            if (project.RequireIssueClosure && remote?.DefaultBranch != project.BaseBranch)
                throw new PlanException("issue_closure_requires_default_branch", "The remote default branch changed after approval.");
            await CheckApprovedBranch(project);
            if (change.Source == "import") operation = await EnsureCheckout(change, operation);
        }
        var baseline = await git.ResolveBase(project);
        foreach (var document in project.DocumentPaths ?? [])
        {
            var size = await git.Git(project.LocalPath, "cat-file", "-s", baseline + ":" + document.Replace('\\', '/'));
            if (size.ExitCode != 0 || !int.TryParse(size.Output.Trim(), out var bytes) || bytes > 16_000 ||
                (await git.Require(project.LocalPath, "cat-file", "-t", baseline + ":" + document.Replace('\\', '/'))) != "blob")
                throw new PlanException("project_document_invalid", "Use tracked documentation files of at most 16 KB on the registered branch.");
        }
        operation = operation with { Stage = "registry_pending" };
        SaveOperation(id, operation);
        Registry.Register(project, replace: change.Previous is not null);
        return Finish(change, operation);
    }

    private async Task<ProjectOperation> EnsureRemote(ProjectChange change, ProjectOperation operation)
    {
        var project = change.Project;
        var remote = await Remote.Inspect(project.Repository);
        var marker = $"Software Factory project [{change.Id}]";
        var isPrivate = change.Visibility == "private";
        if (remote is not null && (!operation.RemoteIntent || remote.Description != marker || remote.Private != isPrivate ||
            operation.RepositoryId is { } known && known != remote.Id))
            throw new PlanException("github_repository_conflict", "The repository name is already in use. Review the remote before retrying.");
        if (remote is null && operation.RepositoryId is not null)
            throw new PlanException("github_repository_missing", "The previously verified repository disappeared. Inspect it before retrying.");
        if (remote is null)
        {
            if (Directory.Exists(project.LocalPath) || change.StagingPath is { } staging && Directory.Exists(staging))
                throw new PlanException("checkout_exists", "A local directory appeared after approval. Inspect it before creating the remote.");
            operation = operation with { RemoteIntent = true };
            SaveOperation(change.Id, operation);
            remote = await Remote.Create(project, isPrivate, marker);
            if (remote.Description != marker || remote.Private != isPrivate ||
                !remote.FullName.Equals(project.Repository, StringComparison.OrdinalIgnoreCase))
                throw new PlanException("github_repository_conflict", "GitHub returned a repository that does not match the approved preview.");
        }
        operation = operation with { RepositoryId = remote.Id, Stage = "remote_verified" };
        SaveOperation(change.Id, operation);
        return operation;
    }

    private async Task<ProjectOperation> EnsureCheckout(ProjectChange change, ProjectOperation operation)
    {
        var project = change.Project;
        var staging = change.StagingPath!;
        if (Directory.Exists(project.LocalPath))
        {
            if (!operation.LocalIntent || operation.CheckoutCommit is null)
                throw new PlanException("checkout_exists", "A directory appeared at the project destination. Its contents were preserved.");
            await git.CheckOrigin(project.LocalPath, project.Repository);
            if (await git.Require(project.LocalPath, "rev-parse", "--verify", "HEAD") != operation.CheckoutCommit)
                throw new PlanException("checkout_changed", "The staged checkout changed after preparation. Review its contents before retrying.");
            return operation;
        }
        if (!operation.LocalIntent)
        {
            if (Directory.Exists(staging)) throw new PlanException("project_staging_exists", "Inspect the unexpected staging directory before retrying.");
            operation = operation with { LocalIntent = true };
            SaveOperation(change.Id, operation);
        }
        if (change.Source == "import")
        {
            if (!Directory.Exists(staging))
            {
                try { await git.Require(Path.GetDirectoryName(staging)!, [.. Remote.CredentialArgs(), "clone", "--branch",
                    project.BaseBranch, "--", Remote.GitUrl(project.Repository), staging]); }
                catch (PlanException)
                {
                    throw new PlanException("clone_incomplete", "Git could not complete the import. Inspect the saved staging path before retrying.");
                }
            }
            await git.CheckOrigin(staging, project.Repository);
        }
        else await Bootstrap(change, staging);
        await Remote.ConfigureCredentialHelper(staging);
        var head = await git.Require(staging, "rev-parse", "--verify", "HEAD");
        if (operation.CheckoutCommit is { } previous && previous != head ||
            await git.Require(staging, "symbolic-ref", "--short", "HEAD") != project.BaseBranch ||
            (await git.Require(staging, "status", "--porcelain=v1", "--untracked-files=all")).Length != 0)
            throw new PlanException("staged_checkout_changed", "The staging directory is not the approved clean checkout. Existing contents were preserved.");
        if (change.Source == "create")
        {
            var existing = await Remote.Branches(project.Repository, staging);
            if (existing.Any(branch => branch != project.BaseBranch))
                throw new PlanException("bootstrap_remote_changed", "The newly created remote contains unexpected branches. Review it before pushing.");
            await git.Require(staging, [.. Remote.CredentialArgs(), "push", "--set-upstream", "origin", $"HEAD:refs/heads/{project.BaseBranch}"]);
        }
        operation = operation with { CheckoutCommit = head, Stage = "checkout_prepared" };
        SaveOperation(change.Id, operation);
        ProjectPaths.CheckLinks(project.LocalPath);
        Directory.Move(staging, project.LocalPath);
        return operation;
    }

    private async Task Bootstrap(ProjectChange change, string path)
    {
        var project = change.Project;
        var readme = Path.Combine(path, "README.md");
        var content = $"# {project.Name}\n";
        Directory.CreateDirectory(path);
        if (Directory.EnumerateFileSystemEntries(path).Any(entry => Path.GetFileName(entry) is not (".git" or "README.md")))
            throw new PlanException("bootstrap_staging_conflict", "Inspect the staging directory. The Factory preserves all existing contents.");
        ProjectPaths.CheckLinks(Path.Combine(path, ".git"));
        if (File.Exists(readme) && ((File.GetAttributes(readme) & FileAttributes.ReparsePoint) != 0 ||
            File.ReadAllText(readme).Replace("\r\n", "\n", StringComparison.Ordinal) != content))
            throw new PlanException("bootstrap_readme_changed", "The staged README has changed. Existing contents were preserved.");
        if (!Directory.Exists(Path.Combine(path, ".git")))
            await git.Require(path, "init", "--initial-branch=" + project.BaseBranch);
        if ((await git.Git(path, "remote", "get-url", "origin")).ExitCode != 0)
            await git.Require(path, "remote", "add", "origin", Remote.GitUrl(project.Repository));
        await git.CheckOrigin(path, project.Repository);
        if (!File.Exists(readme))
        {
            using var file = new FileStream(readme, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(Encoding.UTF8.GetBytes(content));
            file.Flush(flushToDisk: true);
        }
        if ((await git.Git(path, "rev-parse", "--verify", "HEAD")).ExitCode != 0)
        {
            await git.Require(path, "add", "--", "README.md");
            await git.Require(path, "-c", "user.name=" + change.Account.Login, "-c",
                $"user.email={change.Account.Id}+{change.Account.Login}@users.noreply.github.com",
                "-c", "commit.gpgSign=false", "commit", "-m", "Initialize Software Factory project");
        }
    }

    private void VerifyUnique(RegisteredProject project)
    {
        if (Registry.Projects().Any(p => p.Id != project.Id &&
            (p.Repository.Equals(project.Repository, StringComparison.OrdinalIgnoreCase) ||
             ProjectPaths.IsInside(project.LocalPath, p.LocalPath) || ProjectPaths.IsInside(p.LocalPath, project.LocalPath))))
            throw new PlanException("project_already_registered", "Another registered project now owns this checkout or repository.");
    }

    private async Task CheckApprovedBranch(RegisteredProject project)
    {
        if (!(await Remote.Branches(project.Repository, Path.GetDirectoryName(project.LocalPath)!)).Contains(project.BaseBranch, StringComparer.Ordinal))
            throw new PlanException("target_branch_missing", "The approved target branch is no longer present on GitHub.");
    }

    private object Finish(ProjectChange change, ProjectOperation operation)
    {
        ProjectSelector.Refresh(Registry);
        SaveOperation(change.Id, operation with { Stage = "ready" });
        var result = Details(Registry.Project(change.Project.Id));
        var path = runs.RunPath(change.Id, "project-result.json");
        GoalStore.SaveFile(path, result);
        GoalStore.Artifact("project-result.json", path);
        return result;
    }

    private async Task<object> RefreshIssues()
    {
        var delivery = new GoalDelivery(settings, git, fixture, runs.Root, cancellation);
        var choices = new List<OpenIssueChoice>();
        var failures = new List<object>();
        foreach (var project in Registry.Projects().OrderBy(project => project.Id, StringComparer.Ordinal))
        {
            try { choices.AddRange(await delivery.OpenIssues(project.Repository)); }
            catch (PlanException error) { failures.Add(new { project = project.Id, error.Code }); }
        }
        Registry.SaveIssueChoices(choices.ToArray());
        ProjectSelector.Refresh(Registry);
        return new { openIssueCount = choices.Count, failures };
    }

    private object List()
    {
        var latest = runs.List().Where(run => run.Gates is { Length: > 0 })
            .GroupBy(run => (run.Profile.Repository.ToLowerInvariant(), run.Profile.BaseBranch))
            .ToDictionary(group => group.Key, group => group.OrderByDescending(run => run.History?.LastOrDefault()?.At).First());
        var projects = Registry.Projects().OrderBy(project => project.Id, StringComparer.Ordinal)
            .Select(project => Details(project, latest.GetValueOrDefault((project.Repository.ToLowerInvariant(), project.BaseBranch)))).ToArray();
        if (Env.Get("FACTORY_ARTIFACT_DIR") is { } folder && Path.IsPathFullyQualified(folder))
            GoalStore.SaveFile(Path.Combine(folder, "registered-projects.json"), projects);
        return projects;
    }

    private static object Details(RegisteredProject project, WorkflowState? recent = null)
    {
        var tools = project.Automation?.Tools ?? project.Validation.Commands.Select(command => command.Tool).Distinct().ToArray();
        var available = tools.Select(tool => new { name = tool, ready = TechnologyProfiles.Available(tool) }).ToArray();
        string validationStatus = !Directory.Exists(project.LocalPath) ? "checkout_missing" :
            project.Validation.Commands.Any(command => command.WhenAny is { Length: > 0 }) &&
            !project.Validation.Commands.Any(command => command.WhenAny is { Length: > 0 } && TechnologyProfiles.Applies(command, project.LocalPath))
                ? "bootstrap_checks_configured" : "project_checks_configured";
        return new { project.Id, project.Name, technology = project.Automation?.Technology ?? "existing",
            repositoryUrl = "https://github.com/" + project.Repository, project.LocalPath, targetBranch = project.BaseBranch,
            validationStatus, validation = project.Validation, tools = available, project.Automation, project.ResourceClasses, project.McpCapabilities,
            project.RequireIssueClosure, warnings = Warnings(project).ToArray(),
            lastValidation = recent is null ? null : new
            {
                runId = recent.Id, at = recent.History?.LastOrDefault()?.At, passed = recent.Gates!.All(gate => gate.Passed),
                gates = recent.Gates!.Select(gate => new { gate.Id, gate.Passed, gate.Skipped }).ToArray()
            } };
    }

    private static IEnumerable<string> Warnings(RegisteredProject project)
    {
        foreach (var tool in (project.Automation?.Tools ?? []).Where(tool => !TechnologyProfiles.Available(tool)))
            yield return $"{tool} was not found on PATH. Its applicable validation gates will require the tool.";
        if (project.McpCapabilities is { Length: > 0 })
            yield return "Verify the selected MCP servers in Cline before the first ticket requiring them.";
    }

    private object Present(ProjectChange change, ProjectOperation operation)
    {
        var before = change.Previous is null ? "New registration." : JsonSerializer.Serialize(change.Previous, JsonSerializerOptions.Web);
        var after = Encoding.UTF8.GetString(Registry.ProjectBytes(change.Project));
        var changes = change.Previous is null ? "" : ConfigurationDiff(change.Previous, change.Project);
        var description = change.Source switch
        {
            "create" => $"Create a {change.Visibility} GitHub repository, initialise a new checkout, push the initial README to {change.Project.BaseBranch}, and make it the default branch.",
            "import" => "Clone the GitHub repository into a new local checkout.",
            "local" => "Register the existing Git checkout. Git fetch updates remote information and leaves working files intact.",
            _ => "Update the saved registration for future goals. Active goals keep their saved project configuration."
        };
        var path = runs.RunPath(change.Id, "project-preview.md");
        WorkflowStore.WriteText(path, $"# {change.Project.Name}\n\n{description}\n\n" +
            $"Repository: https://github.com/{change.Project.Repository}\n\nCheckout: {change.Project.LocalPath}\n\n" +
            $"GitHub account: {change.Account.Login}\n\nStaging: {change.StagingPath ?? "None"}\n\n" + changes +
            "## Current configuration\n\n    " + before.Replace("\n", "\n    ", StringComparison.Ordinal) +
            "\n\n## Proposed configuration\n\n    " + after.Replace("\n", "\n    ", StringComparison.Ordinal) +
            "\n\n## Checks and warnings\n\n" + string.Join('\n', change.Warnings.Select(warning => "- " + warning)) + "\n");
        GoalStore.Artifact("project-preview.md", path);
        GoalStore.Artifact("project-change.json", runs.RunPath(change.Id, PreviewFile));
        Env.Output("projectPreviewDigest", operation.PreviewDigest);
        return new { change.Id, change.Source, change.Project.Repository, change.Project.LocalPath, change.StagingPath, warnings = change.Warnings };
    }

    private static string ConfigurationDiff(RegisteredProject before, RegisteredProject after)
    {
        var current = JsonSerializer.SerializeToElement(before, JsonSerializerOptions.Web);
        var proposed = JsonSerializer.SerializeToElement(after, JsonSerializerOptions.Web);
        var changed = proposed.EnumerateObject().Where(property =>
            !JsonElement.DeepEquals(current.GetProperty(property.Name), property.Value)).Select(property => property.Name).ToArray();
        return changed.Length == 0 ? "No settings changed.\n\n" : $"Changed settings: {string.Join(", ", changed)}.\n\n";
    }

    private ProjectChange ReadChange(string id, ProjectOperation operation)
    {
        var (change, content) = Plans.Read<ProjectChange>(runs.RunPath(id, PreviewFile), 192 * 1024);
        if (change.Id != id || WorkflowStore.Digest(content) != operation.PreviewDigest)
            throw new PlanException("project_preview_mismatch", "The saved project preview changed. Start a new review.");
        return change;
    }

    private void SaveChange(ProjectChange change) => GoalStore.SaveFile(runs.RunPath(change.Id, PreviewFile), change);
    private void SaveOperation(string id, ProjectOperation operation) => GoalStore.SaveFile(runs.RunPath(id, OperationFile), operation);

    private static int ParseNumber(string value, int min, int max, string field) =>
        int.TryParse(value, out var number) && number >= min && number <= max ? number :
            throw new PlanException("invalid_project_setting", $"Enter a valid {field} between {min} and {max}.");

    private static string[] Values(string environment, string[] fallback, int maxItems, int maxLength, bool splitCommas = true)
    {
        if (Env.Get(environment) is not { } value) return fallback;
        if (value == "-") return [];
        var items = Env.Notes(value, maxItems * (maxLength + 2)).Split(
            splitCommas ? [',', '\r', '\n'] : ['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (items.Length > maxItems || items.Any(item => item.Length > maxLength || item.Any(char.IsControl)))
            throw new PlanException("invalid_project_list", "Shorten the entries in the project configuration form.");
        return items.Distinct(StringComparer.Ordinal).ToArray();
    }
}
