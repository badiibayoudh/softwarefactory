
namespace Factory;

internal sealed partial class GoalWorkflow
{
    private async Task<object> Reconcile()
    {
        var failures = new List<object>();
        var active = Store.Goals().Where(g => g.Stage == "executing" || g.Stage == "blocked" && g.Tickets?.All(t => t.Issue is not null) == true)
            .OrderBy(g => g.Approval?.At).ThenBy(g => g.Id, StringComparer.Ordinal).ToArray();
        foreach (var goal in active)
        {
            cancellation.ThrowIfCancellationRequested();
            try { await Advance(goal); }
            catch (PlanException error)
            {
                var current = Store.Read(goal.Id);
                var updated = current with { Stage = "blocked", Blocker = error.Code };
                Store.Save(updated);
                GoalOutput(updated);
                failures.Add(new { goal.Id, error.Code, error.Message });
            }
        }
        var dashboard = Dashboard();
        if (Env.Get("FACTORY_ARTIFACT_DIR") is { } directory && Path.IsPathFullyQualified(directory))
            GoalStore.SaveFile(Path.Combine(directory, "factory-goals.json"), dashboard);
        return new { dashboard, failures };
    }

    private async Task Advance(DevelopmentGoal goal)
    {
        var tickets = goal.Tickets!;
        var index = Array.FindIndex(tickets, t => t.Stage != "completed");
        if (index < 0)
        {
            CompleteGoal(goal);
            return;
        }
        var active = tickets[index];
        if (active.RunId is { } id && runs.Find(id) is { } run)
        {
            if (run.Stage is "cancelled" or "implementation_failed" or "rejected")
            {
                if (active.Stage != run.Stage) SaveTicket(goal, index, active with { Stage = run.Stage }, "executing");
                throw new PlanException("ticket_stopped", "Review the stopped implementation and start a new approved goal for remaining work.");
            }
            if (run.Stage != "completed")
            {
                if (goal.Stage != "executing" || active.Stage != "implementing")
                    GoalOutput(SaveTicket(goal, index, active with { Stage = "implementing" }, "executing"));
                return;
            }
            active = active with { Stage = "waiting_for_merge", PullRequest = run.PullRequest };
            if (active.PullRequest is null)
                throw new PlanException("pr_missing", "Recover the publication record before moving to the next ticket.");
            if (tickets[index] != active || goal.Stage != "executing")
                goal = SaveTicket(goal, index, active, "executing");

            var merge = await Remote.Merge(goal.Project.Repository, active.PullRequest);
            if (merge is null) return;
            if (merge.HeadRefOid != run.Outcome?.Candidate || merge.BaseRefName != goal.Project.BaseBranch || merge.State == "CLOSED")
                throw new PlanException("merge_review_required", "The PR was closed or its head or target changed. Review it before scheduling dependents.");
            var issue = await Remote.Issue(goal.Project.Repository, active.Issue!.Number);
            if (GoalDelivery.Fingerprint(issue) != active.IssueFingerprint || (merge.State != "MERGED" && issue.State != "OPEN"))
                throw new PlanException("published_issue_changed", "The approved GitHub issue was edited or closed. Review the change before proceeding.");
            if (merge.State != "MERGED") return;
            var mergeCommit = merge.MergeCommit?.Oid;
            if (!Env.IsSha(mergeCommit))
                throw new PlanException("merge_not_verified", "Wait for GitHub to expose the merged commit.");
            if (goal.Project.RequireIssueClosure && issue.State != "CLOSED")
                throw new PlanException("issue_closure_pending", "The approved project policy requires the merged issue to be closed.");
            var fetched = await git.ResolveBase(goal.Project);
            if ((await git.Git(goal.Project.LocalPath, "merge-base", "--is-ancestor", mergeCommit!, fetched)).ExitCode != 0)
                throw new PlanException("merge_not_on_target", "The verified merge commit is not present on the registered base branch.");
            var mergeTree = await git.Require(goal.Project.LocalPath, "rev-parse", mergeCommit + "^{tree}");
            var approvedTree = await git.Require(goal.Project.LocalPath, "rev-parse", run.Outcome!.Candidate + "^{tree}");
            if (mergeTree != approvedTree)
                throw new PlanException("merged_scope_changed", "The merged tree differs from the reviewed candidate. Review the target before scheduling another ticket.");
            goal = SaveTicket(goal, index, active with { Stage = "completed", MergeCommit = mergeCommit }, "executing");
            if (goal.Tickets!.All(t => t.Stage == "completed")) CompleteGoal(goal);
            else GoalOutput(goal);
            return;
        }

        if (active.Ticket.Dependencies.Any(key => tickets.Single(t => t.Ticket.Key == key).Stage != "completed"))
            throw new PlanException("dependency_pending", "Review the prerequisite ticket before starting its dependent.");
        if (Store.Goals().Any(g => g.Id != goal.Id &&
            g.Project.Repository.Equals(goal.Project.Repository, StringComparison.OrdinalIgnoreCase) &&
            g.Project.BaseBranch == goal.Project.BaseBranch && g.Tickets?.Any(t => t.RunId is not null &&
                t.Stage is not ("completed" or "cancelled" or "implementation_failed" or "rejected")) == true &&
            g.Stage is "executing" or "blocked"))
        {
            GoalOutput(goal);
            return;
        }
        if (active.RunId is null && runs.List().Any(r => r.Stage is "implementation_in_progress" or "validating")) return;
        var currentIssue = await Remote.Issue(goal.Project.Repository, active.Issue!.Number);
        if (currentIssue.State != "OPEN" || GoalDelivery.Fingerprint(currentIssue) != active.IssueFingerprint)
            throw new PlanException("published_issue_changed", "The approved GitHub issue was edited or closed. Review the change before proceeding.");
        var baseline = await git.ResolveBase(goal.Project);
        // A target advancing outside the approved ticket sequence requires a new review.
        var expected = tickets.Take(index).LastOrDefault()?.MergeCommit ?? goal.BaseCommit;
        if (baseline != expected)
            throw new PlanException("ticket_base_changed", "The target branch advanced outside this approved sequence. Review the remaining scope against the current base.");
        id = active.RunId ?? "ticket-" + WorkflowStore.Digest(goal.Id + "/" + active.Ticket.Key)[..24];
        if (active.RunId is null)
            goal = SaveTicket(goal, index, active with { RunId = id, Stage = "queue_pending" }, "executing");
        await PrepareTicket(goal, goal.Tickets![index], id, baseline);
        await Admit(id);
        GoalOutput(SaveTicket(goal, index, goal.Tickets![index] with { Stage = "queued" }, "executing"));
    }

    private async Task PrepareTicket(DevelopmentGoal goal, GoalTicketState ticket, string id, string baseline)
    {
        if (Store.Manifest(id) is not null) return;
        var profile = goal.Project.Profile(baseline);
        var context = await ProjectContext(goal.Project, baseline);
        var profilePath = runs.RunPath(id, "goal-project.json");
        var planPath = runs.RunPath(id, "goal-ticket-plan.json");
        GoalStore.SaveFile(profilePath, profile);
        var item = ticket.Ticket.Item(goal.Project);
        GoalStore.SaveFile(planPath, new Plan(1, id, profile.Repository, baseline, ticket.Ticket.Description, [item]));
        var plan = Plans.Check(planPath, profilePath);
        var manifest = new TicketManifest(id, goal.Id, ticket.Ticket.Key, goal.ApprovedDigest!, goal.Project.LocalPath,
            goal.Project.Repository, ticket.Issue!.Number, profilePath, WorkflowStore.Digest(File.ReadAllBytes(profilePath)),
            planPath, plan.Sha256, $"Goal: {goal.Title}\n{goal.Description}\n\nConstraints:\n{goal.Constraints}\n\nGoal acceptance:\n{goal.Acceptance}\n\n{context}",
            ticket.Ticket.ManualAcceptance ?? [], goal.Project.RequireIssueClosure, goal.Project.MinimumAvailablePhysicalMiB,
            ticket.IssueFingerprint!);
        GoalStore.SaveFile(Store.ManifestPath(id), manifest);
    }

    private async Task Admit(string id)
    {
        var program = settings.Tools.Single(t => t.Id == "dagu").Executable;
        if (fixture && Env.Get("FACTORY_TEST_DAGU_HOME") is null)
        {
            WorkflowStore.WriteText(runs.RunPath(id, "fixture-enqueued.txt"), id);
            return;
        }
        var home = fixture ? Env.Require("FACTORY_TEST_DAGU_HOME") : Env.Require("FACTORY_DAGU_HOME");
        var config = Env.Require("FACTORY_DAGU_CONFIG");
        var workflow = Path.Combine(Env.Require("FACTORY_DAGU_WORKFLOWS"), "interactive-ide.yaml");
        var environment = new Dictionary<string, string?>
        {
            ["DAGU_HOME"] = home, ["DAGU_DAGS_DIR"] = Path.GetDirectoryName(workflow),
            ["DAG_RUN_ID"] = null, ["DAG_RUN_STATUS"] = null,
            ["DAGU_AUTH_BUILTIN_INITIAL_ADMIN_USERNAME"] = null, ["DAGU_AUTH_BUILTIN_INITIAL_ADMIN_PASSWORD"] = null
        };
        async Task<CommandResult> Dagu(string action) => await ProcessRunner.Run(program,
            [action, "--dagu-home", home, "--config", config, "--run-id", id, action == "status" ? "interactive-ide" : workflow], null, TimeSpan.FromSeconds(15), cancellation, environment: environment);
        var status = await Dagu("status");
        if (status.ExitCode == 0)
        {
            CheckAdmissionStatus(status);
            return;
        }
        var enqueued = await Dagu("enqueue");
        if (enqueued.ExitCode == 0) return;
        status = await Dagu("status");
        if (status.ExitCode != 0)
            throw new PlanException("ticket_admission_unknown", "Check the Dagu queue for the assigned run ID and retry reconciliation." +
                (fixture ? $" enqueue: {enqueued.ExitCode} {enqueued.Error} status: {status.ExitCode} {status.Error}" : ""));
        CheckAdmissionStatus(status);
    }

    private static void CheckAdmissionStatus(CommandResult status)
    {
        // The pinned Dagu CLI renders its state on the first line of status output.
        var header = status.Output.Split('\n', 2)[0];
        if (header.StartsWith("Failed ", StringComparison.Ordinal) || header.StartsWith("Rejected ", StringComparison.Ordinal) ||
            header.StartsWith("Aborted ", StringComparison.Ordinal) || header.StartsWith("Succeeded ", StringComparison.Ordinal))
            throw new PlanException("ticket_run_ended_without_plan", "Inspect and recover the assigned Dagu run before scheduling work.");
    }

    private void CompleteGoal(DevelopmentGoal goal)
    {
        goal = goal with { Stage = "completed", Blocker = null };
        Store.Save(goal);
        GoalOutput(goal);
    }
}
