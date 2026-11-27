# Goal-driven orchestration — Phase 1 assessment and implementation plan

Phase 1 assessment is complete. Phases 2–7 require explicit operator approval. This document proposes future behavior. The current Factory still starts implementation from an existing issue.

## Current architecture and implementation

| Component | Inspected version | Implemented and reusable | Gap |
|---|---|---|---|
| Software Factory | C:/data/git/softwarefactory, `codex/software-factory` at `ffdfbc8` | The .NET CLI reads an existing issue, validates or generates a structured plan, saves revisions, binds native approval to the saved digest, and creates a dedicated Git worktree. `interactive-ide.yaml` records worker outcomes, runs validation, supports bounded correction, and waits for an explicit publication decision. The GitHub adapter creates or updates a draft PR and posts a deduplicated issue comment. `publish_and_close` uses a closing link for an approved PR targeting the default branch. | Normal intake requires an issue number, profile, base commit and planning input per run. No registry, goal proposal, issue creation, cross-ticket scheduling or external merge reconciliation exists. |
| Factory persistence and resources | `WorkflowState.cs`, `GitWorkspace.cs`, `InteractiveWorkflow.cs`, `Resources.cs` | Atomic file-backed run updates with a host-local mutation lock, branch and worktree ownership checks, clean commit capture, gate evidence binding, and one active worker or validation reservation. | State is scoped to one issue run. There is no goal-to-ticket binding, durable issue-creation intent or cross-ticket progress. Physical memory and commit headroom are diagnostic under the current configuration. |
| ChatGPT Gateway | C:/data/git/chatgpt-gateway, `main` at `55217d3` | Keyless loopback API, explicit transport capabilities, scoped conversations, one model execution slot, mock transport, tool calling and request diagnostics. The live browser extension reports `interactive_ready`, `programmaticRequestReady: true` and `unattendedExecutionReady: false`. | The browser supports the supervised workflow. Automated planning needs an explicitly verified transport that supports unattended execution. |
| Dagu | C:/data/git/dagu, fork `main` at `fd1dd1a65`. The Factory runs installed `2.27.0`, tag `a19e30d4f` in that checkout. | Loopback UI with built-in sign-in, native start parameters, persisted human tasks, approval and push-back actions, artifacts, logs and a queue with `max_concurrency: 1`. | Factory workflow definitions must expose goals and enqueue issue runs. Current human tasks require root DAGs. Validate against the installed tag because the fork's main branch is newer. |
| Cline and GitHub | Installed Cline extension `4.1.28`, GitHub CLI `2.106.0` | VS Code contains the visible coding worker and its existing MCP configuration. The existing handoff works with manual prompt submission. GitHub CLI is authenticated and its local help lists issue creation from body files, labels and dependency flags. | The Factory needs an approved-ticket publication path and GitHub merge reads. Existing IDE discovery cannot prove the configured Cline provider or every MCP connection. |

The prior live smoke run verified one existing issue through Cline, quality validation and approved publication. The newer form bindings were tested in fixtures. Neither result establishes goal intake, multi-ticket scheduling or end-to-end horse drawing.

## Native Dagu feasibility

| Desired screen | Proposed native surface |
|---|---|
| New Goal | A root `goal-intake` Start form with a registered project selector, a title, multiline goal text, optional criteria and constraints, priority, and a permitted planning mode. Generate the project enum from the trusted registry when registration changes. Show only supported execution choices. |
| Goal Overview | Correlated intake, ticket and reconciliation runs, stable goal IDs, and a Markdown progress artifact showing dependencies, draft PRs, merge status and blockers. Dagu shows runtime status and approvals. The artifact shows whether the Factory goal is complete. |
| Plan Review | A proposal artifact plus a native approval and revision action. Collect revision feedback through the form. Partial selection must be validated against the proposal and its dependencies before publication. |
| Interactive Worker | Existing ticket human task with the workspace, prompt artifact, worker assignment, and explicit completion or failure form. Reuse a visible VS Code desktop session. |
| Quality and Publication | Existing gate logs and local review output, with explicit manual acceptance and publication fields. Use native artifact views and links to the GitHub issue and PR. |

An isolated probe with Dagu 2.27.0 accepted a typed project and multiline goal and persisted a root run in `Waiting`. It rejected an unknown project value, accepted a root enqueue with a supplied run ID, refused a duplicate run ID, and rejected a nested DAG containing a human task. The tag's UI source renders enum selectors and text areas. The probe exercised the installed binary and schemas. It did not exercise the browser rendering of the proposed Factory form. [Dagu parameters](https://docs.dagu.sh/writing-workflows/parameters) · [Dagu human tasks](https://docs.dagu.sh/writing-workflows/human-tasks) · [Dagu artifacts](https://docs.dagu.sh/step-types/artifact)

### Decisions

1. **Use native root runs for ticket work.** Keep `interactive-ide` as a root workflow and add an explicit Factory manifest input alongside its existing issue-based entry point. Enqueue each eligible ticket with a deterministic run ID. A short scheduled Dagu reconciliation workflow checks persisted business state and GitHub merge status. It exits after each bounded pass. Dagu owns the queue, scheduling and human waits. The Factory computes eligibility and invokes the supported Dagu CLI. There is no separate worker service. [Dagu queues and execution](https://docs.dagu.sh/server-admin/distributed/)
2. **Keep the browser planner supervised.** The default for the installed Gateway displays a planning prompt in Dagu. The operator submits it through a supported interactive client and pastes the generated structured proposal into a Dagu form. Factory validates and saves the proposal without requiring a hand-authored JSON file. Automated mode calls the Gateway only after verified unattended readiness. Mock mode remains deterministic and fixture-only. Issue publication and reconciliation are deterministic and can proceed when planning transport is unavailable after approval.
3. **Keep Cline visible and reuse its settings.** A Dagu step can request the existing VS Code launcher after the Factory acquires its worker reservation. Test Windows desktop and session behavior, and expose the workspace path if the launcher cannot run interactively. Use manual prompt submission for the first release. Cline documents an exported `startNewTask` method for other extensions. Its public API definition supplies no completion subscription. Any companion integration needs separate live verification. [Cline extension API](https://github.com/cline/cline/blob/main/apps/vscode/src/exports/README.md) · [Cline API type](https://github.com/cline/cline/blob/main/apps/vscode/src/exports/cline.d.ts)
4. **Use file-backed business state.** Reuse the Factory's atomic-store pattern with a schema version, a host mutation lock and separate immutable proposal files. Dagu owns runtime attempts, approval actors, timestamps and outcomes. Factory records the event binding and derived domain status. GitHub owns issue and PR truth, including merge and closure. Preserve the existing one-worker reservation and memory diagnostics. The previous change removed the fixed 4,096 MiB limit. A configurable threshold can be available as an opt-in project policy for the low-memory recovery scenario.

## Proposed architecture

~~~mermaid
flowchart LR
    User[Operator in Dagu] --> Intake[Goal intake root run]
    Intake --> Registry[Factory project registry]
    Intake --> Proposal[Resolve base and validate proposal]
    Proposal --> Review{Native proposal approval}
    Review -->|Request changes| Proposal
    Review -->|Approve| Issues[Factory publishes approved issues]
    Review -->|Reject| Rejected[Goal rejected]
    Issues --> Reconcile[Dagu reconciliation workflow]
    Reconcile --> Queue[Dagu root ticket queue]
    Queue --> Worker[Existing interactive IDE root run]
    Worker --> Cline[Cline in VS Code]
    Cline --> Gateway[ChatGPT Gateway]
    Cline --> MCP[Existing MCP tools]
    Worker --> Quality[Quality gates and human publication approval]
    Quality --> GitHub[GitHub issue and PR]
    GitHub --> Reconcile
    Reconcile --> Progress[Goal progress in Dagu]
    Proposal -->|Authorized model call| Gateway
~~~

## Proposed domain and persistence

| Entity | Durable fields and invariants |
|---|---|
| Project | Stable ID, display name, trusted checkout path, GitHub repository, configured base branch, allowed context paths, validation profile, commands, execution and planning policy, MCP requirements, publication policy and optional resource settings. Reuse existing profile fields. Resolve commit SHAs for runs. |
| Goal | Stable goal ID, project ID, initial Dagu run ID, operator requirements, constraints, priority, selected modes, active proposal revision, status and blocker. Record revisions for changed requirements. |
| Proposal revision and approval | Immutable typed proposal, input context and Git base, version/digest, compliance check results, Dagu node/attempt/actor reference, selected ticket keys, and revision feedback. Dependency and priority changes create a new reviewable revision. |
| Ticket | Stable key within the goal, scope, criteria, complexity, risks, dependency keys, priority, validation requirements, approved proposal revision, GitHub issue identity, and durable scheduling and publication intents. |
| Ticket manifest and results | Run ID and attempt, issue identity, implementation base, approved ticket content fingerprint, project profile derived for the run, and links to existing handoff, candidate, quality, manual acceptance and publication records. PR number and merge commit remain distinct from candidate commit. |

Keep trusted project registration outside normal per-goal input. Validate repository identity and configured branch using Git and GitHub CLI. Fetch only the configured origin branch, resolve the immutable remote revision and report dirty checkouts. Prepare from the verified base in an isolated worktree without resetting the existing checkout. Collect bounded documents from explicitly registered relative paths. Treat issue bodies, repository documents and model proposals as data. They cannot expand the repository, execute shell commands, change allowed tools, or write issue labels outside project policy. Pass user text through typed inputs and files rather than string-built shell commands.

## Proposed workflow and recovery

1. **Intake and plan.** Dagu captures the goal and project. Factory loads registry context, resolves the base and prepares the planner input. Schema validation checks identifiers, required acceptance criteria, bounded scope, known dependencies, cycles, priority, and the supported validation profile. Review an immutable proposal artifact with the ticket list and recommended order. The horse goal should produce one ticket. In partial approval, an approved ticket must include each required prerequisite in the approved set or reference a verified satisfied dependency. A reviewer edits requirements or priorities by requesting a revised proposal before publishing.
2. **Create approved issues.** Record an intent per ticket before the first GitHub write. Include a deterministic goal/ticket marker, approved revision, description, criteria, constraints and validation in the issue. Apply allowlisted labels and native dependency links when authorized. Record each GitHub issue number and URL independently. After an ambiguous create result, reconcile against a uniquely matching marker in the expected repository across open and closed issues. Use bounded lookup and require reconciliation if the outcome stays uncertain. Publish dependency relationships only after both issue identities are known. [GitHub issue dependencies](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/creating-issue-dependencies)
3. **Schedule and implement.** Dagu runs the reconciliation workflow. Factory selects one eligible ticket in dependency and priority order, fetches the current remote base and checks for drift or issue edits. An integration change expected from a prerequisite automatically advances the base and is recorded in the ticket manifest. Material changes to scope or context return the affected work for review. Generate the implementation plan and profile using approved ticket data, then enqueue the existing root workflow. A recorded stable run ID makes retries reconcilable. Dagu prepares the worktree and prompts, while a shared worker reservation prevents overlapping coding or heavy validation.
4. **Validate and publish.** The operator confirms the stopped Cline worker and submits its outcome through Dagu. The Factory captures the clean worktree commit and validates its ancestry. Automated checks use trusted project commands. Manual criteria are attested by the operator. For the horse, a syntax check can compile the source without leaving `__pycache__` artifacts, and the operator verifies the actual drawing. Failed checks produce correction feedback within the existing retry budget. Human publication approval retains `publish_and_close` for a full fix. Existing report generation stays deterministic and local.
5. **Wait for integration and continue.** Draft PR publication moves a ticket to `waiting_for_merge`. The next dependent ticket becomes eligible only after GitHub confirms the expected PR was merged and its merge result is present on the freshly fetched target branch. Check the recorded merge commit for squash or rebase flows rather than treating candidate ancestry as required. Check issue closure when it is part of the approved policy. An externally closed or redirected issue with no verified merge is a blocker requiring review. Record the final goal summary when all approved tickets meet their completion rule.

~~~mermaid
stateDiagram-v2
    [*] --> ResolvingProject
    ResolvingProject --> Planning
    Planning --> WaitingForPlanApproval
    WaitingForPlanApproval --> Planning : revision requested
    WaitingForPlanApproval --> Cancelled : rejected
    WaitingForPlanApproval --> PublishingIssues : approved revision
    PublishingIssues --> Executing : issue identities recorded
    PublishingIssues --> Blocked : ambiguous write
    Executing --> WaitingForMerge : PR published
    WaitingForMerge --> Executing : verified merge, eligible ticket
    WaitingForMerge --> Completed : all approved tickets complete
    Executing --> Blocked : worker or prerequisite blocked
~~~

~~~mermaid
stateDiagram-v2
    [*] --> WaitingForDependencies
    WaitingForDependencies --> Ready
    Ready --> WaitingForIDE : root run admitted
    WaitingForIDE --> Implementing
    Implementing --> Validating : stopped and completed
    Validating --> WaitingForIDE : bounded correction
    Validating --> WaitingForFinalApproval : automated gates passed
    WaitingForFinalApproval --> WaitingForIDE : request changes
    WaitingForFinalApproval --> WaitingForMerge : publish
    WaitingForFinalApproval --> Cancelled : decline
    WaitingForMerge --> Completed : integration verified
    WaitingForDependencies --> Blocked : prerequisite cancelled or failed
~~~

A retry reconciles the durable intent with the authority for that action. GitHub issue markers reconcile issue sends, Dagu run IDs reconcile enqueue, and existing worktree and candidate identities reconcile implementation. Stop or failed is distinct from completed. Where browser, VS Code or Dagu restarts interrupt work, preserve the last known assignment and let the operator resume it. Release the worker slot only after explicit stop or safe reconciliation. Publish logs with goal, ticket, issue, Dagu and handoff IDs. Exclude credentials and full prompts from routine diagnostics.

## Repository changes after approval

| Repository | Planned change |
|---|---|
| Software Factory | Add a project registry, goal/proposal store and commands, issue creation and merge reconciliation in the delivery adapter, and typed manifest inputs for `interactive-ide`. Reuse plan validation, Git workspace, quality gates, approvals and publication. Add native goal-intake and reconciliation YAML, registry examples, fixtures and operator runbook. |
| Dagu fork | The pinned release supports the proposed root-run design. Keep the fork and installed version in place for initial implementation. Revisit a small patch only if native forms or artifact rendering fail an acceptance criterion that cannot be solved in the Factory. |
| ChatGPT Gateway | Use the existing capabilities and chat API. Keep Gateway scope to LLM communication. |
| Smoke-test repository | Use a separately authorized live test after implementation. Submit the horse goal and cover visual acceptance before publication. Regressions operate on disposable local repositories and mocks. |

## Phases and acceptance criteria

| Phase | Acceptance criteria |
|---|---|
| 1 — Assessment | Inspect the three checkouts and installed runtime. Record baseline results, verified Dagu constraints, architecture, persistence, risks and acceptance criteria. Operator approves before Phase 2. |
| 2 — Registry and intake | Register the smoke-test project once. Native Dagu form accepts a project and multiline goal with no per-goal environment or file setup. Resolve a non-main branch in a fixture, automatically pin its fetched commit, preserve dirty files, and recover stored goals after restart. |
| 3 — Planning and approval | Interactive form works with browser-only capability and no unattended calls. Mock and authorized automatic paths validate the same typed proposal. Verify one-ticket horse plan, multi-ticket dependencies, partial selection consistency and rejected or revised proposals causing zero issue writes. |
| 4 — Issues and scheduling | Approved plans create uniquely correlated issues with criteria, validation, labels and dependencies. Simulate a create response or persistence failure partway through a batch. Recovery creates no duplicates. Dagu queues only eligible root ticket runs under stable IDs and demonstrates sequential A → B → C ordering. |
| 5 — IDE integration | Automatically derive the manifest, profile, base and prompt. On Windows open the correct VS Code worktree through the supported CLI, verify persisted completion belongs to its assignment, and keep a second worker pending across process restarts. |
| 6 — Quality, publication and next ticket | A failed quality command opens a bounded correction. Visual acceptance is recorded for the horse. Publication requires an explicit human decision. Observe an external merge, verify the integrated base and optional issue closure, then queue the correct dependent ticket. Rejection, cancellation or material base drift cannot advance dependencies. |
| 7 — Recovery and live operation | Run all regression scenarios, restart while waiting for implementation, simulate Gateway and GitHub outages, and document recovery. Verify the live horse scenario in the approved disposable repository using the Dagu UI, manual Cline supervision and a human merge. Distinguish what fixtures verify from what was observed live. |

## Technical risks and Phase 1 evidence

- Dagu Start form choices may need reloading after registry changes. Native typed project inputs and root queues worked in the probe. Browser-level form parity, artifacts and restart behavior remain Phase 2 and Phase 7 checks.
- Both schedulers and users can race around issue creation, merge visibility or worktree changes. Stable intent IDs, same-repository revalidation and explicit ambiguity handling prevent replay from changing the approved target. Test cancellation and a rebased or squash-merged prerequisite.
- GUI launch depends on the Windows user session. Cline's installed extension and native launcher are available. An automated Cline lifecycle channel remains unverified.
- The installed browser Gateway is interactive-ready. Silent unattended fallback remains outside the design. Keep local deterministic operations available when model planning is waiting or blocked.
- The current memory reading was 2,812 MiB available physical RAM. This is a point-in-time measurement. Keep the one-worker lease and bounded validation. Test an optional configured threshold separately from the default diagnostic mode.
- The Factory Release build, Gateway readiness fixtures and interactive Dagu/Factory fixture passed. The first Gateway baseline run passed 68 of 69 tests and reported one connection reset in the local-origin test. The full isolated rerun passed all 69 tests. The reset did not recur.
