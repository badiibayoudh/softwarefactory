
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Factory;

internal sealed class InteractiveWorkflow(LocalSettings settings, bool fixture, CancellationToken cancellation)
{
    private readonly WorkflowStore store = new(fixture);
    private readonly GitWorkspace git = new(fixture, cancellation);
    private readonly IWorker worker = new IdeWorker(fixture);
    private const string Waiting = "waiting_for_ide_worker";
    private const string Working = "implementation_in_progress";
    private const string Reviewing = "waiting_for_final_approval";

    public object Status(string? id) => id is null
        ? new { runs = store.List().OrderByDescending(run => run.History?.LastOrDefault()?.At).Select(Summary).ToArray(), resources = Resources.Check() }
        : Summary(store.Read(Env.RunId(id)));

    public async Task<object> Execute(string command, string? explicitId)
    {
        var id = Env.RunId(explicitId);
        using var gate = await store.Lock(cancellation);
        if (command == "plan") return await PlanRun(id);
        if (command == "sync") return Sync(store.Find(id));
        var run = store.Read(id);
        return command switch
        {
            "prepare" => await Prepare(run),
            "start" => await Start(run),
            "start-ticket" => run.Ticket is null ? Summary(run) : await Start(run, emitHandoff: false),
            "report" => await Report(run),
            "validate" => await Validate(run),
            "publish" => await Publish(run),
            _ => throw new PlanException("invalid_run_command", "Choose plan, prepare, start, report, validate, publish, or status.")
        };
    }

    private async Task<object> PlanRun(string id)
    {
        var current = store.Find(id);
        var feedback = Feedback();
        var source = Env.Get("DAG_PUSHBACK") is { } pushBack ? WorkflowStore.Digest(pushBack) : "";
        if (current is not null)
        {
            if (current.PlanSourceDigest == source) return PlanOutput(current);
            RequireStage(current, "waiting_for_plan_approval");
            if (source.Length == 0) throw WrongStage();
        }
        var ticket = new GoalStore(store).Manifest(id);
        var profilePath = ticket?.ProfilePath ?? Env.Require("FACTORY_PROJECT_PROFILE");
        var (profile, profileBytes) = Plans.Read<ProjectProfile>(profilePath, 32 * 1024);
        Planning.CheckProfile(profile);
        var gateway = GatewayHealth.BaseUri(settings.Gateway)?.AbsoluteUri.TrimEnd('/')
            ?? throw new PlanException("loopback_v1_required", "Configure the loopback Gateway API base before preparing a plan.");
        var repository = Path.GetFullPath(ticket?.RepositoryPath ?? Env.Require("FACTORY_REPOSITORY_PATH"));
        await git.CheckProject(repository, profile);
        var number = ticket?.IssueNumber ?? 0;
        if (ticket is null && (!int.TryParse(Env.Require("FACTORY_ISSUE_NUMBER"), out number) || number <= 0))
            throw new PlanException("invalid_issue_number", "Supply a positive GitHub issue number.");
        var issue = ticket is not null
            ? await VerifyTicket(ticket, profile)
            : current?.Issue ?? await new Delivery(settings, git, fixture, cancellation).ReadIssue(profile, number);
        if (current is not null && (current.Issue.Number != number || current.RepositoryPath != repository || current.Gateway != gateway ||
            !File.ReadAllBytes(ProfilePath(id)).AsSpan().SequenceEqual(profileBytes)))
            throw new PlanException("project_changed", "Open a new run for a different repository, issue or trusted profile.");
        var nextRevision = (current?.PlanRevision ?? 0) + 1;
        if (nextRevision > 20) throw new PlanException("plan_revision_limit", "Start a new run after resolving the outstanding planning issues.");
        var draft = store.RunPath(id, $"plan-{nextRevision}.json");
        byte[] bytes;
        if (profile.PlanningMode == "gateway")
            bytes = Encoding.UTF8.GetBytes(await Planning.Generate(gateway, profile, issue, feedback, fixture, cancellation));
        else
            (_, bytes) = Plans.Read<Plan>(ticket?.PlanPath ?? Env.Require("FACTORY_PLAN_PATH"), 128 * 1024);

        var digest = WorkflowStore.Digest(bytes);
        if (current?.PlanDigest == digest)
            throw new PlanException("plan_revision_unchanged", "Save a revised plan addressing the push-back before retrying this step.");
        if (current is null) WorkflowStore.Write(ProfilePath(id), profileBytes);
        WorkflowStore.Write(draft, bytes);
        var checkedPlan = Plans.Check(draft, ProfilePath(id));
        if (source.Length != 0) WorkflowStore.WriteText(store.RunPath(id, $"plan-feedback-{nextRevision}.txt"), feedback);
        var state = new WorkflowState(id, Env.Get("DAG_RUN_ID") ?? id, "created", issue, profile, repository, gateway, checkedPlan.Sha256,
            nextRevision, source, History: current?.History, Ticket: ticket).Move("planning").Move("waiting_for_plan_approval");
        store.Save(state);
        return PlanOutput(state);
    }

    private object PlanOutput(WorkflowState run)
    {
        var plan = PlanPath(run);
        if (Plans.Check(plan, ProfilePath(run.Id)).Sha256 != run.PlanDigest)
            throw new PlanException("plan_artifact_changed", "The durable plan revision has changed. Reconcile it before resuming.");
        Env.Output("planSha256", run.PlanDigest);
        Env.Output("planPath", plan);
        if (run.Ticket is not null) GoalStore.Artifact("ticket-plan.json", plan);
        return new { run.Id, run.Stage, plan, run.PlanDigest, run.PlanRevision };
    }

    private async Task<object> Prepare(WorkflowState run)
    {
        var id = run.Id;
        var planPath = PlanPath(run);
        var planDigest = Plans.Check(planPath, ProfilePath(id)).Sha256;
        if (planDigest != run.PlanDigest || (!run.PlanApproved && !Plans.Approved(planDigest, run.DaguRunId)))
            throw new PlanException("approval_mismatch", "Approve the exact saved plan revision before preparing the worktree.");

        if (run.Stage is Waiting or Working) return HandoffOutput(run);
        var correcting = run.Stage is "quality_gate_failed" or "waiting_for_correction" or Reviewing or "blocked";
        if (correcting)
        {
            if (Env.Get("DAG_PUSHBACK") is null && Env.Get("FACTORY_CORRECTION") != "1")
                throw new PlanException("correction_not_requested", "Use Dagu Request changes to authorize a correction on this run.");
            if (run.Handoff!.Attempt > run.Profile.Validation!.MaxCorrections)
                throw new PlanException("correction_limit", "The correction budget is exhausted. Start a new approved run.");
            if (Env.Get("FACTORY_SCOPE_CHANGED") is "1" or "true")
                throw new PlanException("scope_changed", "Start a new run and approve the revised scope before continuing.");
        }
        else RequireStage(run, "waiting_for_plan_approval", "preparing_workspace");

        var attempt = (run.Handoff?.Attempt ?? 0) + 1;
        var branch = "codex/factory-" + id.ToLowerInvariant();
        var workspace = store.WorktreePath(id);
        var handoff = new Handoff($"{id}-{attempt}", attempt, workspace, branch, store.RunPath(id, $"prompt-{attempt}.md"));
        var details = new List<string>();
        if (correcting && run.Stage is "waiting_for_correction" or "blocked" && run.Outcome is { } outcome)
            details.Add(outcome.Notes);
        if (correcting && run.Gates is not null)
            details.AddRange(run.Gates.Where(gate => !gate.Passed)
                .Select(gate => $"{gate.Id} failed with exit {gate.ExitCode}. Log: {gate.Log}"));
        details.Add(Feedback());
        if (run.Ticket is { } ticket) await VerifyTicket(ticket, run.Profile);
        if (!correcting) store.Save((run with { PlanApproved = true }).Move("preparing_workspace"));
        await git.EnsureWorkspace(run, workspace, branch);
        var (plan, planBytes) = Plans.Read<Plan>(planPath, 128 * 1024);
        if (WorkflowStore.Digest(planBytes) != run.PlanDigest)
            throw new PlanException("plan_artifact_changed", "The durable plan revision has changed. Restore the approved plan.");
        WorkflowStore.WriteText(handoff.PromptPath, worker.Prompt(run, plan, handoff, run.Gateway, string.Join('\n', details)));
        run = (run with { Handoff = handoff, PlanApproved = true, Gates = null, EvidenceDigest = null, Review = null,
            PublicationDigest = null }).Move(Waiting);
        store.Save(run);
        return HandoffOutput(run);
    }

    private object HandoffOutput(WorkflowState run)
    {
        var handoff = run.Handoff!;
        Env.Output("handoffId", handoff.Id);
        Env.Output("workspace", handoff.Workspace);
        Env.Output("promptPath", handoff.PromptPath);
        Env.Output("factoryRunId", run.Id);
        Env.Output("workerInstructions", run.Ticket is null
            ? $"Start Factory run {run.Id} using the CLI. Then open the saved prompt."
            : "The Factory reserved the worker and opens the workspace before the outcome form. Copy cline-prompt.md from Artifacts into Cline.");
        if (run.Ticket is not null) GoalStore.Artifact("cline-prompt.md", handoff.PromptPath);
        return new { run.Id, run.Stage, handoff };
    }

    private async Task<object> Start(WorkflowState run, bool emitHandoff = true)
    {
        if (run.Stage == Working) return emitHandoff ? HandoffOutput(run) : Summary(run);
        RequireStage(run, Waiting);
        if (store.List().Any(other => other.Id != run.Id && other.Stage is Working or "validating"))
            throw new PlanException("worker_slot_in_use", "An existing run owns the coding or validation slot. Confirm it stopped first.");
        if (run.Ticket is { } ticket)
        {
            CheckMemory(ticket);
            await VerifyTicket(ticket, run.Profile);
        }
        if (!fixture)
        {
            var ide = worker.Check();
            if (!ide.Ready) throw new PlanException(ide.Code, "Verify VS Code and the Cline extension before starting.");
            var gateway = await GatewayHealth.CheckAsync(run.Gateway, GatewayCheckMode.Interactive, cancellation);
            if (!gateway.Ready && !gateway.UnattendedExecutionReady)
                throw new PlanException(gateway.Code, "Verify the configured Gateway and use the same provider settings in Cline.");
        }
        var handoff = run.Handoff!;
        await git.CheckWorkspace(run, handoff.Workspace, handoff.Branch);
        if (!File.Exists(handoff.PromptPath)) throw new PlanException("handoff_missing", "Reconcile the missing handoff artifact.");
        run = run.Move(Working);
        store.Save(run);
        try { worker.Open(run); }
        catch (PlanException)
        {
            store.Save(run.Move(Waiting));
            throw;
        }
        return emitHandoff ? HandoffOutput(run) : Summary(run);
    }

    private async Task<object> Report(WorkflowState run)
    {
        var id = Env.Require("FACTORY_HANDOFF_ID");
        var result = Env.Require("FACTORY_WORKER_OUTCOME");
        var candidate = Env.Get("FACTORY_CANDIDATE_SHA");
        var notes = Env.Notes(Env.Get("FACTORY_WORKER_NOTES"));
        var next = result switch
        {
            "completed" => "implementation_completed", "failed" => "implementation_failed", "cancelled" => "cancelled",
            "changes_requested" => "waiting_for_correction", "blocked" => "blocked", _ => throw WrongStage()
        };
        if (Env.Get("FACTORY_WORKER_STOPPED") != "true")
            throw new PlanException("worker_still_running", "Stop or pause Cline and explicitly confirm the worker is no longer running.");
        if (candidate is not null && (result != "completed" || !Env.IsSha(candidate)))
            throw new PlanException("invalid_candidate", "An explicit candidate must be a full Git commit ID for a completed implementation.");
        var prior = run.Outcomes?.SingleOrDefault(item => item.HandoffId == id);
        if (prior is not null)
        {
            var replay = new WorkerOutcome(id, result, candidate ?? prior.Candidate, notes);
            if (prior != replay || run.Handoff?.Id != id)
                throw new PlanException("worker_outcome_conflict", "This handoff already has a different or stale outcome.");
            return Summary(run);
        }
        if (run.Handoff?.Id != id) throw new PlanException("handoff_mismatch", "Report the current handoff ID.");
        if (result == "completed")
        {
            RequireStage(run, Working);
            candidate = await git.Candidate(run, candidate);
        }
        else RequireStage(run, Working, Waiting);
        var outcome = new WorkerOutcome(id, result, candidate, notes);
        run = (run with { Outcomes = [.. run.Outcomes ?? [], outcome] }).Move(next);
        store.Save(run);
        return Summary(run);
    }

    private async Task<object> Validate(WorkflowState run)
    {
        if (run.Stage is "implementation_failed" or "cancelled")
            throw new PlanException(run.Stage, "The worker outcome is recorded. Quality validation was not started.");
        if (run.Stage is "blocked" or "waiting_for_correction" or "quality_gate_failed")
            return Evidence(run, run.Stage);
        if (run.Stage == Reviewing) return Evidence(run, "mandatory_gates_passed");
        RequireStage(run, "implementation_completed", "validating");
        if (store.List().Any(other => other.Id != run.Id && other.Stage is Working or "validating"))
            throw new PlanException("worker_slot_in_use", "Finish the active worker or validation before running checks.");
        if (run.Ticket is { } ticket) CheckMemory(ticket);
        var candidate = run.Outcome!.Candidate!;
        await git.Candidate(run, candidate);
        var handoff = run.Handoff!;
        run = run.Stage == "validating" ? run : run.Move("validating");
        store.Save(run);
        var results = new List<GateEvidence>();
        foreach (var command in run.Profile.Validation!.Commands)
        {
            var timer = Stopwatch.StartNew();
            var skipped = !TechnologyProfiles.Applies(command, handoff.Workspace);
            CommandResult result;
            try
            {
                result = skipped
                    ? new(0, "Skipped. No applicable scaffold marker was found at the repository root.", "", false)
                    : await TechnologyProfiles.Run(command, handoff.Workspace, cancellation, ValidationEnvironment);
            }
            catch (PlanException error)
            {
                result = new(-1, "", error.Message, false);
            }
            var log = store.RunPath(run.Id, $"gate-{handoff.Attempt}-{command.Id}.log");
            WorkflowStore.WriteText(log, $"Exit: {result.ExitCode}. Timed out: {result.TimedOut}. Output capped: {result.Truncated}.\n{result.Output}\n{result.Error}");
            results.Add(new(command.Id, result.ExitCode, result.ExitCode == 0, result.Truncated, timer.ElapsedMilliseconds, log, WorkflowStore.Digest(File.ReadAllBytes(log)), skipped));
            await git.Candidate(run, candidate);
        }

        run = run with { Gates = [.. results] };
        if (results.Any(result => !result.Passed))
        {
            run = run.Move("quality_gate_failed");
            store.Save(run);
            return Evidence(run, run.Stage);
        }
        var changed = await git.Require(handoff.Workspace, "diff", "--no-ext-diff", "--name-status", run.Profile.BaseCommit, candidate, "--");
        var report = $"## Issue\nRefs {run.Issue.Url}\n\n## Candidate\n{candidate}\n\n## Changed files\n    " +
            changed.Replace("\n", "\n    ") + "\n\n## Checks\n" +
            string.Join('\n', results.Select(result => $"- {result.Id}: {(result.Skipped ? "skipped, scaffold absent" : "passed")} ({result.DurationMs} ms, log SHA-256 {result.Sha256})")) +
            $"\n\nRun: {run.Id} · Approved plan SHA-256: {run.PlanDigest}\n";
        if (run.Ticket is { } goalTicket)
        {
            var commits = await git.Require(handoff.Workspace, "log", "--format=%h %s",
                $"{run.Profile.BaseCommit}..{candidate}");
            report += $"\n## Goal and ticket\n{goalTicket.GoalId} / {goalTicket.TicketKey}\n\n## Commits\n"
                + "    " + commits.Replace("\n", "\n    ") + "\n";
            if (goalTicket.ManualAcceptance.Length > 0)
                report += "\n## Manual acceptance\n" + string.Join('\n', goalTicket.ManualAcceptance.Select(item => "- " + item)) + "\n";
            report += $"\n## Proposed pull request\n{handoff.Branch} into {run.Profile.BaseBranch}\n";
        }
        var evidence = WorkflowStore.Digest(report);
        WorkflowStore.WriteText(ReviewPath(run), report);
        run = (run with { EvidenceDigest = evidence }).Move(Reviewing);
        store.Save(run);
        return Evidence(run, "mandatory_gates_passed");
    }

    private object Evidence(WorkflowState run, string result)
    {
        Env.Output("qualityStatus", result);
        Env.Output("evidenceSha256", run.EvidenceDigest ?? "not-ready");
        Env.Output("reviewPath", run.EvidenceDigest is null ? store.RunPath(run.Id, $"prompt-{run.Handoff!.Attempt}.md") : ReviewPath(run));
        if (run.Ticket is not null)
        {
            foreach (var gate in run.Gates ?? [])
                GoalStore.Artifact(Path.GetFileName(gate.Log), gate.Log);
            if (run.EvidenceDigest is not null)
                GoalStore.Artifact("publication-review.md", ReviewPath(run));
        }
        return Summary(run);
    }

    private async Task<object> Publish(WorkflowState run)
    {
        if (run.Stage == "completed") return Summary(run);
        var reviewed = Env.Get("FACTORY_DAGU_EVIDENCE_SHA256");
        var sameRun = reviewed is not null && Env.Get("DAG_RUN_ID") == run.DaguRunId;
        var decision = sameRun ? Env.Get("FACTORY_DAGU_PUBLICATION_DECISION") : null;
        var notes = Env.Notes(Env.Get("FACTORY_REVIEW_NOTES"));
        if (decision == "decline" && notes.Length > 0 && run.Stage is Reviewing or "quality_gate_failed" or "blocked" or "waiting_for_correction")
        {
            store.Save((run with { Review = new(reviewed!, notes) }).Move("rejected"));
            throw new PlanException("publication_declined", "The operator declined publication.");
        }
        RequireStage(run, Reviewing, "creating_pull_request");
        var approved = reviewed is null ? Env.Get("APPROVED_EVIDENCE_SHA256") : sameRun ? reviewed : null;
        var closeIssueOnMerge = decision == "publish_and_close";
        var authorized = reviewed is null ? Env.Get("FACTORY_PUBLISH_APPROVED") == "true" : decision is "publish" or "publish_and_close";
        var body = ReviewPath(run);
        if (!authorized || approved is null || approved != run.EvidenceDigest || notes.Length == 0 ||
            WorkflowStore.Digest(File.ReadAllBytes(body)) != approved)
            throw new PlanException("final_approval_mismatch", "Review the candidate and gates, record the review, and authorize publication of the saved evidence.");
        var manualAcceptanceConfirmed = run.Ticket?.ManualAcceptance.Length > 0 && sameRun && Env.Get("FACTORY_DAGU_MANUAL_ACCEPTED") == "true";
        if (run.Ticket is { } ticket)
        {
            if (ticket.ManualAcceptance.Length > 0 && !manualAcceptanceConfirmed)
                throw new PlanException("manual_acceptance_pending", "Confirm the manual acceptance criteria in the Dagu publication form.");
            if (ticket.RequireIssueClosure && !closeIssueOnMerge)
                throw new PlanException("issue_closure_required", "This project requires publish_and_close for a resolved ticket.");
            if (run.Stage != "creating_pull_request") await VerifyTicket(ticket, run.Profile);
        }
        var review = new Review(approved, notes, closeIssueOnMerge, manualAcceptanceConfirmed);
        if (run.Review is not null && run.Review != review)
            throw new PlanException("final_approval_conflict", "Resume using the same recorded approval and review.");
        if (run.Gates is not { Length: > 0 } gates || gates.Any(gate => !gate.Passed ||
            WorkflowStore.Digest(File.ReadAllBytes(gate.Log)) != gate.Sha256))
            throw new PlanException("gate_evidence_changed", "Restore the original check logs before publication.");
        var candidate = run.Outcome!.Candidate!;
        await git.Candidate(run, candidate);
        var delivery = new Delivery(settings, git, fixture, cancellation);
        if (closeIssueOnMerge)
            await delivery.CheckIssueClosureTarget(run.Profile.Repository, run.Profile.BaseBranch);
        if (run.Stage != "creating_pull_request")
        {
            var publication = candidate + ":" + approved + (closeIssueOnMerge ? ":close-on-merge" : "");
            run = (run with { Review = review, PublicationDigest = WorkflowStore.Digest(publication) }).Move("creating_pull_request");
            store.Save(run);
        }
        if (run.PullRequest is null || !fixture)
        {
            var snapshot = store.RunPath(run.Id, $"approved-pr-{approved}.md");
            var content = File.ReadAllBytes(body);
            if (WorkflowStore.Digest(content) != approved)
                throw new PlanException("final_approval_mismatch", "Restore the original approved review artifact.");
            if (run.Ticket is not null)
            {
                // Keep operator criteria in the local reviewed artifact. The PR allows only the explicitly approved issue link.
                var checks = string.Join('\n', gates.Select(gate => "- " + gate.Id + (gate.Skipped ? " skipped (scaffold absent)" : " passed")));
                content = Encoding.UTF8.GetBytes(
                    $"Refs {run.Issue.Url}\n\nFactory run {run.Id} validated candidate {candidate}.\n\n## Quality gates\n{checks}\n");
            }
            if (closeIssueOnMerge)
                content = [.. Encoding.UTF8.GetBytes($"Closes #{run.Issue.Number}\n\n"), .. content];
            WorkflowStore.Write(snapshot, content);
            var pr = await delivery.Publish(run, candidate, snapshot);
            run = run with { PullRequest = pr };
            store.Save(run);
        }
        await delivery.UpdateIssue(run);
        run = run.Move("completed");
        store.Save(run);
        return Summary(run);
    }

    private async Task<IssueSnapshot> VerifyTicket(TicketManifest ticket, ProjectProfile profile)
    {
        var goal = new GoalStore(store).Read(ticket.GoalId);
        if (await git.ResolveBase(goal.Project) != profile.BaseCommit)
            throw new PlanException("ticket_base_changed", "The target branch advanced. Review the ticket against the current base before continuing.");
        var issue = await new GoalDelivery(settings, git, fixture, store.Root, cancellation).Issue(ticket.Repository, ticket.IssueNumber);
        if (issue.State != "OPEN" || GoalDelivery.Fingerprint(issue) != ticket.IssueFingerprint)
            throw new PlanException("published_issue_changed", "The issue was edited or closed. Review the approved requirements before continuing.");
        return issue;
    }

    private static void CheckMemory(TicketManifest ticket)
    {
        if (ticket.MinimumAvailablePhysicalMiB is { } minimum && (Resources.Check().AvailablePhysicalMiB ?? 0) < minimum)
            throw new PlanException("insufficient_available_memory", $"Free memory to meet the registered {minimum} MiB minimum, then retry.");
    }

    private object Sync(WorkflowState? run)
    {
        var status = Env.Get("DAG_RUN_STATUS");
        if (run is null) return new { status };
        if (status is not ("rejected" or "aborted" or "failed") || run.DaguStatus == status) return Summary(run);
        run = run with { DaguStatus = status };
        if (status == "rejected" && run.Stage is "waiting_for_plan_approval" or Reviewing or "quality_gate_failed" or "blocked" or "waiting_for_correction")
            run = run.Move("rejected");
        if (status == "aborted" && run.Stage == Waiting)
            run = run.Move("cancelled");
        store.Save(run);
        return Summary(run);
    }

    private static string Feedback()
    {
        if (Env.Get("FACTORY_FEEDBACK") is { } manual) return Env.Notes(manual);
        if (Env.Get("FEEDBACK") is { } dagu) return Env.Notes(dagu);
        return "";
    }

    private static readonly IReadOnlyDictionary<string, string?> ValidationEnvironment = new Dictionary<string, string?>
    {
        ["GH_TOKEN"] = null, ["GITHUB_TOKEN"] = null, ["OPENAI_API_KEY"] = null, ["GH_ENTERPRISE_TOKEN"] = null,
        ["GITHUB_ENTERPRISE_TOKEN"] = null, ["DAGU_OUTPUT_FILE"] = null
    };

    private object Summary(WorkflowState run) => new { run.Id, run.DaguRunId, run.Stage,
        issue = new { run.Issue.Number, run.Issue.Url }, goal = run.Ticket?.GoalId, ticket = run.Ticket?.TicketKey, run.PlanDigest, run.PlanRevision, run.PlanApproved, run.Handoff, run.DaguStatus, run.Gateway,
        outcome = run.Outcome is { } outcome ? new { outcome.Result, outcome.Candidate } : null,
        run.Gates, run.EvidenceDigest, reviewPath = run.EvidenceDigest is null ? null : ReviewPath(run),
        closeIssueOnMerge = run.Review?.CloseIssueOnMerge, manualAcceptanceConfirmed = run.Review?.ManualAcceptanceConfirmed, run.PullRequest, run.History };
    private string ProfilePath(string id) => store.RunPath(id, "profile.json");
    private string PlanPath(WorkflowState run) => store.RunPath(run.Id, $"plan-{run.PlanRevision}.json");
    private string ReviewPath(WorkflowState run) => store.RunPath(run.Id, $"review-{run.Handoff!.Attempt}.md");

    private static void RequireStage(WorkflowState run, params string[] allowed)
    {
        if (!allowed.Contains(run.Stage)) throw WrongStage();
    }

    private static PlanException WrongStage() => new("invalid_workflow_transition", "Check the Factory run status and current Dagu step.");
}
