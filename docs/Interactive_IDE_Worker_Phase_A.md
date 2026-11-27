# Interactive IDE worker — Phase A assessment and implementation plan

**Status:** Phase A complete, implementation pending operator approval.

**Baseline:** Software Factory `codex/software-factory` at `d9106c7`, ChatGPT Gateway `main` at `55217d3`. Both working trees were clean at inspection.

## Current architecture and gaps

| Area | Implemented today | Gap against the interactive IDE objective |
|---|---|---|
| Gateway communication | `server.mjs` listens on loopback and checks Host and Origin. `communication/gateway.mjs` provides shared and scoped keyless APIs, one active slot, a bounded queue and cancellation. Browser, mock and optional upstream adapters advertise distinct capabilities. The Monitor reports request diagnostics. | The Factory can use the existing public API. Gateway health is a connectivity and capability signal. It cannot confirm that Cline selected the correct provider or that a browser turn will complete. No Gateway code change is required for the initial IDE handoff. |
| Browser and MCP | The extension handles chat continuity and attachments. The Gateway validates and returns tool calls. The existing tests cover Cline, Continue, Godot, Mobile and Context7 message shapes or mock round trips. | Real Cline provider settings, workspace selection and the operator's MCP servers still need a live check. The Factory has no MCP launcher and should reuse the installed Cline configuration. |
| Factory CLI and readiness | `Program.cs` exposes diagnostics, resource sampling and exact plan revision verification. `GatewayHealth.cs` validates loopback API bases and distinguishes interactive HTTP readiness, simulated readiness and verified unattended execution. Plain `doctor` requires the unattended Gateway path. Even `doctor --interactive` checks for the pinned Cline CLI because `LocalSettings.cs` always includes it. | Add IDE, planning and project-validation readiness checks. Make Cline CLI optional for the default IDE mode and preserve explicit unattended and simulation checks. The existing diagnostic alone cannot establish IDE readiness. |
| Intake and planning | The project profile identifies a repository and base commit. `Plans.cs` validates that base, plan shape, scope, criteria, dependencies and SHA-256. The planner role document and sample plan exist. | There is no GitHub issue retrieval adapter, issue-to-plan binding or model invocation that produces the validated artifact. Issue text and model output require validation before any execution. |
| Dagu and approvals | `factory-smoke.yaml` checks a mock Gateway. `validate-plan.yaml` waits for native approval and verifies the original digest again when resumed. Dagu is configured for a one-run local queue, with its own loopback sign-in. | No workflow chains approval to workspace creation, holds a durable worker reservation across human waits, or processes IDE outcomes. Existing tests cover approve/reject and changed revisions. Requesting modifications and passing feedback to replanning need a dedicated test. |
| Workspace and worker | The tool installer pins Cline CLI 3.0.76 as well as Dagu and GitHub CLI. VS Code and the Cline extension are independently installed on this host. | Neither a headless execution adapter nor an IDE worker, verified worktree lifecycle, task artifacts, result handling or worker recovery exists. Preserve existing headless preflight as a compatibility surface. |
| Quality gates and delivery | The CLI builds, and test scripts exercise the Gateway, Dagu and plan checks. `validationProfile` is part of the project profile. | There are no project quality gate runners, correction handoffs, approved-commit checks, PR reconciliation or GitHub issue updates. |
| Resources and visibility | `Resources.cs` samples Windows physical and commit headroom against 4,096 MiB. Dagu provides durable step history. Gateway Monitor covers communication. | The memory check is a diagnostic, and Dagu releases its running slot while waiting for a person. There is no durable reservation for an IDE session, nor a Factory run summary tying an issue, approvals, artifacts and outcomes together. |

Earlier roadmap entries describe the superseded bearer-key design and planned headless execution. The current Gateway uses scoped URL namespaces and permits local access without keys. These namespaces isolate conversation and tool history. Local processes can discover and use them, so they are unsuitable as security credentials. Gateway sessions expire and reset at restart. Factory workflow artifacts must therefore have an independent lifetime.

## Proposed architecture

```mermaid
flowchart LR
    human[Operator] --> dagu[Dagu UI and native gates]
    dagu --> cli[Factory CLI commands]
    cli --> github[GitHub issue and PR]
    cli --> artifacts[(Local run artifacts)]
    cli --> git[Git worktree and validation]
    cli --> prompt[Open workspace and show prompt]
    prompt --> human
    human --> cline[Cline in VS Code]
    cline --> mcp[Existing Cline MCP servers]
    cline --> gw[Loopback Gateway]
    cli -->|When planning backend is authorized| gw
    gw --> backend[Configured backend]
    gw --> monitor[Gateway Monitor]
    human -->|Report worker outcome| dagu
```

### ADR 1 — Dagu owns orchestration

Keep the current .NET CLI as a set of short-lived commands invoked by Dagu. Use native approvals for plan and final approval, and a native human task for IDE outcome collection. Dagu owns waits, step dependencies, attempts and its approval history. Factory records bind domain artifacts to a run and validate business transitions before side effects. Use Dagu run IDs to link the two histories. The installed Dagu 2.27.0 exposes human-task completion and push-back commands. Exercise approval rewind and queued resume behavior with the pinned version in Phase C. [Dagu human-in-the-loop](https://docs.dagu.sh/writing-workflows/human-in-the-loop)

### ADR 2 — Manual Cline handoff first

The default `interactive-ide` worker prepares a Markdown prompt and optionally opens the verified worktree using the VS Code command-line interface. Use the existing VS Code user profile so the operator keeps Cline history, checkpoints and their MCP settings. Reuse an already appropriate window when the operator chooses to, and avoid replacing a different busy window. Open once when preparing a new handoff, with an explicit reopen option on recovery. The operator reviews the prompt and submits it in Cline. Cline remains the place to supervise edits, approve commands and tools, pause or cancel the task. [VS Code command line](https://code.visualstudio.com/docs/configure/command-line) · [Cline extension listing](https://cline.bot/install)

Cline documents `startNewTask` as an export for another VS Code extension. The inspected 4.1.28 bundle contains that API name and lifecycle hook names. Static inspection did not establish runtime behavior on Windows. The public export type lacks a task-status or completion subscription. Consider a small, opt-in extension only after verifying that it starts in the intended workspace without interfering with an active Cline task. A future lifecycle signal may supplement telemetry. The operator's outcome and Dagu's quality gates remain the acceptance record. [Cline export documentation](https://github.com/cline/cline/blob/main/apps/vscode/src/exports/README.md) · [Cline public API type](https://github.com/cline/cline/blob/main/apps/vscode/src/exports/cline.d.ts)

Use one worker contract for preparation and outcomes. Initial inputs are run ID, issue identity, approved plan digest, repository/base, workspace, prompt file, Gateway selection and attempt. Results identify the handoff, outcome, optional notes, candidate commit and evidence. An optional headless implementation would produce the same result. It requires a verified unattended Gateway, isolated CLI state and safe cancellation. Existing CLI diagnostics remain available, and the first IDE milestone does not depend on implementing a headless adapter.

### ADR 3 — Separate readiness and local worker admission

Report six distinct checks in `doctor`: Gateway connectivity, interactive model requests, IDE worker, planning, quality gates and unattended execution. The IDE check covers VS Code, the extension, configured Gateway/model compatibility and actionable provider or workspace checks. Extension install detection is weaker than live provider verification. Planning checks whether the configured Gateway mode is permitted for the intended call, or whether a validated plan artifact is available for the manual flow. Quality readiness checks the selected trusted validation profile and required tools. Keep the existing explicit unattended path and fixture-only simulation mode.

Use Gateway for every Factory-managed model call. Automatic model planning or review from a Dagu step requires a backend authorized for those calls. The existing browser's HTTP capability is insufficient evidence. When that backend is unavailable, support operator-supplied plans through the existing validator and human code review, and expose the blocked automatic readiness check. The browser integration stays available for supported operator-driven use. Keep Gateway loopback-only and avoid any new browser automation. [OpenAI Europe terms](https://openai.com/policies/eu-terms-of-use/) · [OpenAI general terms](https://openai.com/policies/terms-of-use/)

Keep one Factory-managed coding worker on the host. Acquire a host-local reservation before IDE activation and hold it across Dagu waits and restarts until the operator confirms the worker stopped. Use a short-held interprocess lock around durable reservation updates. Recovery shows the owner and asks the operator to reconcile an interrupted handoff before releasing it. A timer cannot establish that an IDE task stopped. Use the existing 4,096 MiB physical and commit thresholds before worker activation and heavy validation. Do not run heavy gates alongside active coding. Independently started Cline tasks remain under operator control.

## Workflow and recovery

```mermaid
stateDiagram-v2
    [*] --> Created
    Created --> Planning
    Planning --> AwaitPlanApproval
    AwaitPlanApproval --> Planning : request changes and record feedback
    AwaitPlanApproval --> Rejected : reject plan
    AwaitPlanApproval --> PreparingWorkspace : approve exact plan digest
    PreparingWorkspace --> WaitingForIDE
    WaitingForIDE --> Implementing : operator starts
    Implementing --> Validating : operator reports completed commit
    Implementing --> Failed : operator reports failed
    Implementing --> Cancelled : operator confirms stopped
    Implementing --> Blocked : report blocker
    Implementing --> WaitingForCorrection : operator requests changes
    Validating --> WaitingForCorrection : a mandatory gate fails
    Validating --> AwaitFinalApproval : all gates and review pass
    WaitingForCorrection --> WaitingForIDE : authorize a bounded new attempt
    WaitingForCorrection --> AwaitPlanApproval : approved scope changes
    AwaitFinalApproval --> WaitingForCorrection : request changes
    AwaitFinalApproval --> Rejected : reject delivery
    AwaitFinalApproval --> Publishing : approve exact candidate and evidence
    Publishing --> Completed : reconcile PR and update issue
    Publishing --> Blocked : remote outcome requires reconciliation
```

1. **Intake and plan.** Read the issue through `gh issue view --json` with an explicit repository. Validate that it is open, belongs to the selected project and has actionable requirements and criteria. Store an issue snapshot. Prepare plan JSON from the eligible Gateway backend or the operator's draft. Validate against the trusted project profile and record the issue identity, plan digest and verified base together. Dagu request-changes produces a new revision with feedback. Rejection stops the run. Before workspace mutation, reverify the exact approved revision. [GitHub issue CLI](https://cli.github.com/manual/gh_issue_view)
2. **Handoff.** Use a deterministic Factory-owned branch and Git worktree from the approved commit. Check current repository identity, dirty state and worktree ownership before reusing anything. Refuse conflicting branches/worktrees and leave uncommitted files untouched. Store the handoff outside tracked sources. Include issue and requirements, approved plan and constraints, affected files, coding standards, acceptance and tests, expected deliverables and a list of relevant operator-configured MCP capabilities. Keep prompts and logs out of routine status output.
3. **Worker outcome.** Collect completed, failed, cancelled, changes requested or blocked at the Dagu human task. Require the handoff ID and, for completion, a candidate commit from the assigned worktree. Preserve the workspace and outcome on failure or cancellation. Once the outcome is persisted, release the coding reservation only when the operator confirms the task stopped. A blocked run can retry the same safe step when resolved. A new attempt uses a new handoff ID. If Dagu stopped while Cline was active, reconcile the IDE first.
4. **Validation and correction.** Resolve bounded allowlisted build/test/format/static-analysis/security commands from an operator-controlled validation profile. Keep exit codes, durations and bounded log artifacts. Run against the candidate SHA in a clean validation checkout or verify it stayed unchanged across checks. Record acceptance evidence and review. Request manual MCP validation if no supported deterministic project check exists. Generate correction prompts from failed checks and operator feedback, tied to the same run. Use one operator-authorized correction attempt by default, then stop for an explicit decision. Material scope changes require fresh plan approval.
5. **Final approval and delivery.** Present candidate SHA, changed paths, test results, acceptance and review, and proposed PR text. Bind approval to the candidate SHA and evidence digest. If either changes, repeat validation or review as appropriate. Only an explicit approval covering publication authorizes pushing the approved commit and creating or updating its PR. Look up by repository, target base, exact head owner/branch and stored PR identity. Check the remote head and reconcile ambiguous results before retrying. Record the PR identity before updating the issue, and make issue updates repeatable. Never publish or merge in the fixture suite. [GitHub PR creation](https://cli.github.com/manual/gh_pr_create) · [GitHub PR lookup](https://cli.github.com/manual/gh_pr_view)

Use run-owned artifact directories below the configured Factory state root in local application data. Store a schema version and Dagu ID with issue/profile snapshot, immutable plan and digest, worker attempt receipts, structured outcome, candidate SHA and gate results, final approval digest and PR identity. Use validated transitions and atomic replacement for run state. Deduplicate worker results by handoff ID and outcome identity. An identical replay acknowledges the stored result, while a conflicting or stale result is rejected. A restart reads the last consistent artifact and Dagu history before resuming. Issue content, model output, file paths and GitHub responses are data. Restrict commands, paths, remotes and credentials to operator-managed configuration. Retain failure artifacts with bounded logs. Use a CLI status view and Dagu for issue, pending gate, worker, evidence, resources and history. The Gateway Monitor continues to show transport events.

## Configuration and files

Continue using the existing trusted JSON project profile for per-project settings, existing environment overrides for host configuration and Dagu YAML for orchestration. Proposed defaults are `execution.mode = interactive-ide`, `execution.maxParallelAgents = 1`, both approval gates required, `ide.autoOpenWorkspace = true`, model `auto` and the existing loopback `FACTORY_GATEWAY_URL`. Keep the 4,096 MiB floor and allow trusted profiles to require more. Let profiles select a constrained quality gate set and correction limit. Optional headless mode selects different readiness prerequisites and uses the same workflow contracts. Avoid adding a second YAML configuration reader.

| Files | Proposed change |
|---|---|
| `src/Factory.Cli/Program.cs`, `LocalSettings.cs`, `Doctor.cs`, `Resources.cs` | Mode-aware readiness and worker admission, configuration validation and CLI commands for handoff/status. |
| `src/Factory.Cli/GatewayHealth.cs`, `Plans.cs`, `agents/planner.md`, `templates/` | Reuse capabilities and plan validation. Add a bounded Gateway planning adapter, issue/digest binding, plan prompt and project/worker examples. |
| New modules under `src/Factory.Cli/` | Worker contract, IDE adapter and Markdown renderer, Git worktree and GitHub adapters, artifact store/reservation, quality gate runner. Keep one CLI assembly. |
| `workflows/validate-plan.yaml`, new IDE workflow under `workflows/`, `config/dagu.yaml` | Extend native approvals and add IDE/correction/final review stages. Keep workflow scheduling and waiting in Dagu. Update only configuration needed by the new workflow. |
| `scripts/Install-Tools.ps1`, `scripts/Start-Dagu.ps1`, `scripts/Test-*.ps1`, `tests/`, `README.md` | Make CLI install optional for IDE mode, preserve existing diagnostics, add Windows fixtures and the live runbook. |
| Gateway public HTTP API and Monitor | Reuse unchanged for the initial handoff. If a contract gap is demonstrated, scope it to communication and test it separately. |

## Phase acceptance and validation

| Phase | Acceptance evidence |
|---|---|
| A — Assessment | Baseline commits and observed behavior recorded. Existing Gateway and Factory regression evidence, gaps, workflow, proposed ownership and milestones documented. The operator approves the plan before B starts. |
| B — Worker foundation | Test default IDE mode with no Cline CLI and separately test existing unattended/simulated preflight. Validate configuration, generate the complete prompt deterministically, prepare a verified worktree, protect dirty/conflicting checkouts and verify the launcher arguments with a fixture. Demonstrate that a failed readiness check has a specific diagnostic. |
| C — Dagu and worker lifecycle | Fixture issue intake and plan generation through the mock Gateway, native approve/reject/request changes, persistent handoff, restart/resume, all five worker outcomes, duplicate-event handling, and denial of a second worker or low-memory launch. Exercise recovery with fresh CLI processes and a pinned Dagu instance. |
| D — Quality and PR | Run passing and failing checks against exact candidates. Exercise bounded correction and revalidation. Reject dirty or changed candidates and stale approval digests. Produce PR evidence and verify approved publication, duplicate prevention and issue-update recovery with a fake GitHub adapter. |
| E — Windows acceptance | Rerun Gateway and Factory fixtures and document setup, operation and recovery. Perform a separate supervised end-to-end Windows run with one agent, a permitted model path, sufficient memory and an approved disposable GitHub repository. Verify Cline can submit through the configured Gateway and use the operator's MCP setup, and that Dagu resumes through validation and final review. Record each unmet live prerequisite explicitly. |

### Phase A results and limitations

- **Gateway regression:** 69/69 passed with `node --test --test-concurrency=1 --test-reporter=spec` on the inspected revision. Browser tests use an extension/DOM fixture and upstream tests use injected responses.
- **Factory regression:** Release build passed with zero warnings and errors. `Test-GatewayReadiness.ps1`, `Test-Factory.ps1` and `Test-Approval.ps1` passed. The latter verified Dagu resume, rejection and edited-revision rejection. No live Cline task was opened.
- **Host:** VS Code 1.147.0, Cline extension files 4.1.28, Dagu 2.27.0, Node 24.22.3 and .NET SDK 10.0.404 observed. The memory sample showed 2,080 MiB available physical RAM and 13,700 MiB commit headroom. The 4,096 MiB floor returned `memory_deferred`. This is a point-in-time readiness result.
- **Live services:** The local capability probe at `127.0.0.1:18790` received connection refused during this assessment. The specification's earlier keyless success is separate evidence. `gh auth status` exited 1. A reachable Gateway and GitHub access to an approved repository are needed for live acceptance. No real model request, GitHub mutation or IDE worker run was performed in Phase A.
