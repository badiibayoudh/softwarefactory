# Personal AI Software Factory
## Architecture, requirements and implementation specification

**Version:** 1.0 — 26 November 2026  
**Status:** Approved technology direction; proposed implementation details  
**Audience:** AI coding agents and maintainers  
**Deployment:** Local-first Windows 11 PC, initially 16 GB RAM  
**Primary existing repository:** [chatgpt-gateway — fix/chatgpt-dom-compatibility](https://github.com/badiibayoudh/chatgpt-gateway/tree/fix/chatgpt-dom-compatibility)  
**Companion specification:** `Gateway_Monitor_Implementation_Proposal.md`

## 1. Mission and success criteria

Build a reusable personal software factory that turns a product requirement into approved development issues, tested code, reviewed pull requests and deliverable artifacts. The factory must work for different technology stacks, including Node.js, .NET, Angular and Godot/.NET Android applications.

The owner provides objectives, approves meaningful architectural/product decisions and authorizes integration or release. AI agents handle planning, implementation and review; deterministic tools perform scheduling, Git operations, builds, tests and quality enforcement.

The first demonstrable end-to-end workflow is:

> Requirement → structured plan → human approval → GitHub issue → isolated Cline run → validation → review → pull request → CI checks → human approval/merge.

The second milestone is two independent issues running concurrently without mixing their code, agent state, LLM sessions or responses, and without exceeding the PC's resource budget. Simultaneous model inference is NOT required for this milestone.

### 1.1 Confirmed architectural decisions

| Concern | Decision |
|---|---|
| Project management | GitHub Issues and GitHub Projects are the authoritative backlog and project board. |
| Workflow orchestration | Dagu, running locally, is the workflow engine, scheduler and workflow-monitoring UI. |
| Agent execution | Cline CLI (or its supported SDK only if necessary); keep existing interactive VS Code usage. |
| LLM access | One logical provider endpoint: the existing customized Gateway. All AI-dependent roles use it. |
| Gateway scope | Communication, protocol translation, request/session isolation, backpressure and diagnostics only. |
| Factory-specific code | Small modular .NET CLI and libraries; use PowerShell for simple wrappers. |
| Version control and isolation | Git branches and Git worktrees. |
| CI/CD | GitHub-hosted Actions for eligible tasks; direct on-demand local execution for hardware-specific validation. |
| Monitoring | Dagu UI for workflows and the existing Gateway Monitor design for LLM communication. |
| Hardware | Local-first, resource-aware execution; no requirement to install a self-hosted GitHub runner. |
| Release authority | Human approval by default; no autonomous production deployment or merge in MVP. |

### 1.2 Constraints

- Prefer existing open-source capabilities over recreating them. No second scheduler, general workflow engine, custom Kanban system or second primary workflow dashboard.
- No requirement for Kubernetes, Docker, Redis, RabbitMQ, a separate web backend, or an external database in the MVP.
- All AI-dependent modules use the same Gateway base URL; no agent-specific direct upstream credentials or fallback to another provider. The provider-facing transport remains internal to the Gateway.
- **Unattended automation must use an authorized, supported programmatic LLM transport.** The existing consumer ChatGPT browser-based transport is not a supported automation API. Preserve the Gateway's client-facing abstraction, but do not extend browser automation for unattended factory execution or use multiple tabs/accounts, retries or attachments to circumvent service limits. Build and test multi-client behavior against a deterministic mock transport, then validate against a permitted supported backend. If such a backend is unavailable, stop at mock/infrastructure validation and report the live integration blocker. A consumer subscription is not an API entitlement.
- No silent truncation of current requirements, unresolved tool results, source code or tool schemas. Respect upstream quotas and explicit rate-limit errors.
- Secure defaults, bounded histories, least privilege, reproducible tests and actionable failure reports are mandatory.

## 2. Target architecture

```mermaid
flowchart TD
    U[Product owner] --> D[Dagu workflows and approval UI]
    D <--> G[GitHub Issues / Projects / PRs]
    D --> F[Factory CLI and domain modules]
    F --> P[Planning / architecture role]
    F --> A[Cline worker A]
    F --> B[Cline worker B]
    F --> R[Review / failure-analysis role]
    P --> L[Shared Gateway API]
    A --> L
    B --> L
    R --> L
    L --> T[Authorized LLM transport]
    A --> W1[Git worktree A]
    B --> W2[Git worktree B]
    F --> V[Local build / test / resource leases]
    F --> G
    G --> CI[GitHub-hosted CI / artifacts]
    L -. communication events .-> M[Gateway Monitor]
    F -. correlated run evidence .-> D
```

### 2.1 Responsibilities and ownership

| Component | Owns | Must not own |
|---|---|---|
| GitHub | Issues, issue dependencies, board status, PRs, remote checks, releases | Local process lifecycle or LLM request queues |
| Dagu | DAG execution, dependency sequencing, approval steps, run history, job queues | Chat session selection, Git business rules, an independent issue backlog |
| Factory CLI | Domain operations, agent launch, issue validation, workspace provisioning, resource admission, evidence and reconciliation | A replacement DAG engine, LLM transport, unbounded retry service |
| Cline | Agent execution, context, tool invocation and local code changes | Final merge authorization, resource scheduling, issue status truth |
| Gateway | Model request processing, authenticated client/session boundaries, protocol compatibility, request queue, limits and telemetry | Issue planning, task scheduling, Git worktrees, test execution or MCP execution |
| Validation tools | Actual exit codes, test reports, artifact checks | AI-generated claims of test success |

Dagu coordinates work. The Factory CLI is an adapter and policy layer, not another orchestrator. A planning agent can invoke the Gateway, but Dagu does not need an LLM to decide dependencies or resource availability.

### 2.2 The missing Gateway capability

The primary communication requirement is **multi-client access with independent sessions and safe request multiplexing**. Multiple Cline workers must be able to submit requests to one logical endpoint. The Gateway may serialize upstream inference initially, while local tool execution and builds overlap. This is different from adding multiple model slots or running more browser sessions.

Other missing factory capabilities remain: programmatic Cline execution, issue planning, workspace isolation, quality gates, resource admission, and workflow recovery. Multi-client support alone does not create a software factory.

## 3. Implementation baseline and discovery

Before edits, inspect the current Gateway checkout and record exact commit, branch, local modifications, dependencies, tests and current behavior. Preserve unrelated user work; create a dedicated implementation branch from the actual intended base.

Inspect `server.mjs`, `chat-history.mjs`, `chat-tools.mjs`, `chat-input.mjs`, `background.js`, `content.js`, `manifest.json`, configuration, README and tests where present. Check `/health`, `/metrics`, `/v1/chat/completions`, cancellation and any monitoring endpoints that now exist. Earlier proposals identify these files/routes, but are not proof of the current checkout's contents. Determine whether concurrent requests are already accepted, how conversations and tool definitions are keyed, and whether active/pending responses are globally scoped. Do not rewrite working modules simply because a new specification suggests a different name.

Verify installed versions of Node.js, .NET SDK, Git, GitHub CLI, Dagu and Cline CLI. Check Cline CLI headless mode, supported OpenAI-compatible configuration, per-process session/state isolation, machine-readable output and cancellation. Pin known-good versions in documentation. Validate Dagu YAML against the installed version; the workflow examples in this specification are conceptual rather than tested manifests.

Record findings in `docs/BASELINE.md` and maintain `IMPLEMENTATION_ROADMAP.md`. Run the current regression suite before and after modifications. Treat live transport authorization and Cline compatibility as explicit go/no-go gates. Do not claim that a feature already works until tested.

## 4. Modular repository layout

Keep the Gateway separate from the factory repository. Reuse existing application repositories.

```text
chatgpt-gateway/                    # existing Node.js communication service
  existing source and tests
  communication/                    # proposed logical modules, adapt existing layout
    session-registry.mjs
    request-queue.mjs
    transport-contract.mjs
    error-mapping.mjs
  monitoring/                       # reuse companion monitoring proposal
  dashboard/
  tests/

software-factory/                   # new repository
  workflows/                        # Dagu DAG definitions, checked into Git
    plan-feature.yaml
    implement-issue.yaml
    review-change.yaml
    validate-change.yaml
    release.yaml                    # later
  agents/                           # versioned role prompts
    planner.md
    architect.md
    developer.md
    reviewer.md
    test-analyst.md
  src/
    Factory.Core/                   # domain contracts and policy
    Factory.Cli/                    # composition root and commands
    Factory.GitHub/                 # gh adapter and reconciliation
    Factory.Cline/                  # headless worker adapter
    Factory.Gateway/                # typed LLM client for non-Cline roles
    Factory.Workspaces/             # Git worktree lifecycle
    Factory.Resources/              # admission control and leases
    Factory.Validation/             # deterministic validation and evidence
    Factory.State/                  # durable domain mappings, if needed
  scripts/                          # thin PowerShell entrypoints
  templates/                        # issues, PRs, factory project manifests
  config/                           # non-secret configuration samples
  tests/
  docs/
  IMPLEMENTATION_ROADMAP.md
  README.md
```

These are logical boundaries, not mandatory separate assemblies. Combine small modules in a single project initially if the interfaces remain independent and testable. Use one .NET CLI executable, dependency injection at the composition root and adapters around Git, GitHub, Cline and Gateway. No long-running .NET service is required. Dagu starts CLI commands as needed. Use file-backed run artifacts and Dagu history first; introduce embedded SQLite for transactional domain mappings/leases only when justified. Do not duplicate Dagu's execution state.

Runtime worktrees, logs, local configuration, credentials and artifacts must live outside version-controlled sources. Add `.gitignore` rules and document cleanup/retention.

## 5. Gateway multi-client requirements (GW)

### GW-01 — Stable API and authentication

Keep one OpenAI-compatible endpoint (existing default `http://localhost:18790/v1`, verify actual configuration). Preserve working chat completions, supported streaming/non-streaming contracts, tool calls, model identifiers, cancellation and health/metrics. Bind to loopback by default. Maintain existing auth and origin safeguards. Provide clear compatibility documentation and meaningful errors. Do not add breaking required fields to legacy clients silently.

All authorized factory clients must have a trusted, unique client/run identity. Identity is scoped to an authenticated principal; correlation headers are never authorization by themselves. Reject mismatches or unknown ownership. Session isolation must be proven even when clients share identical prompts and tool schemas.

### GW-02 — Identity and session isolation

Distinguish:

- `principalId`: authenticated client/credential scope, never the credential itself;
- `clientId`: worker/adapter instance;
- `sessionId`: distinct conversation within that client;
- `requestId`: unique completion request;
- `factoryRunId`, `issueRef`, `role`: optional correlation metadata, not credentials;
- `toolCallId`: identifier scoped to its originating request/session.

Use an explicit supported identity mechanism for factory clients. Candidate designs: per-worker scoped credentials resolved by the Gateway, or supported custom headers combined with verified principal/session registration. Inspect Cline's actual configurable fields first. If a client cannot supply custom headers, use a tested scoped credential/profile or a minimal local adapter that adds trusted metadata. Do not fork Cline merely for cosmetic headers. Legacy requests without proven identity use a safe non-reusing isolated mode or reject unsupported session reuse with an actionable error; never guess identity from a matching transcript alone.

A session's owner, tool-schema state and optional continuation state must remain bound to that session. Different workers with identical history must never share response or tool state. Reject conflicting simultaneous mutations within a session; serialize its dependent turns. No shared mutable global active conversation as the authoritative identity. Keep session state bounded with expiry; never evict in-flight sessions. On restart, safely reconstruct from authorized client context or report a recoverable session reset rather than silently attaching to an uncertain session.

### GW-03 — Bounded request queue and backpressure

Accept multiple authenticated client connections and independent requests. Dispatch only up to the authorized backend's concurrency limit. Start with one active inference slot and up to two factory workers. Use FIFO or round-robin across independent sessions with starvation avoidance. Enforce global and per-client queue limits, maximum request size, queue-wait timeout and processing timeout. Return explicit overload/timeout errors and retry guidance where known. Do not repeatedly submit an already completed or ambiguously submitted request.

Request state model:

```text
received -> validated -> queued -> dispatched -> streaming -> completed
                              |         |           |
                              +---------+-----------+-> failed / cancelled / timed_out
```

Every request reaches exactly one terminal state; late completion cannot satisfy a different request. Scope callbacks and response routing to the request ID plus owning session. Release a model slot only when completion/cancellation is acknowledged or safe termination is established. Queued cancellation removes just that request. Active cancellation propagates where supported and otherwise marks the outcome uncertain until reconciled. Client disconnect and transport failure must not leak queue slots or deliver results to another session.

### GW-04 — Supported transport abstraction

Preserve the public Gateway endpoint as the factory's sole provider abstraction. Separate generic queue/session/protocol logic from transport-specific execution. Define a capability contract for streaming, cancellation, tools, context limits and authorized concurrency. Implement a deterministic fake transport for integration tests and a supported programmatic backend adapter for unattended operation. Do not simulate supported capabilities or claim exact usage if unavailable. A backend unavailable to the owner is a blocker, not permission to automate the consumer UI or bypass limits.

No requirement for two simultaneous upstream requests in v1. Increasing concurrency is a later configuration change, allowed only after checking provider capabilities, limits, session safety and observed resource usage.

### GW-05 — Context and tool-call correctness

Measure logical input context separately from actual transmitted bytes. Preserve existing safe context handling and optimize only where protocol semantics remain intact. Use explicit identity and exact schema/version matches for any supported reuse. Validate tool calls and associate results with the correct session and call ID. Reject unknown or ambiguous IDs. The Gateway never executes Cline tools or MCP commands.

Use authoritative token usage when supplied; otherwise provide documented estimates and identify them in monitoring. Verify client interpretation of usage and context-limit errors. Never present locally counted upload attempts as remaining account quota. Reject oversized or unsupported inputs clearly; respect upstream usage restrictions, and do not upload or retry as a workaround.

### GW-06 — Telemetry and diagnostics

Integrate with `Gateway_Monitor_Implementation_Proposal.md` rather than develop a second dashboard. Extend its existing request tracker/events with safe correlation fields, per-session queue counts, active slots, queue time, service time, terminal outcomes and error classification. Distinguish queued versus processing and generated tool requests versus results actually observed.

Events are sanitized and bounded. No raw credentials, prompts, private source, screenshots or tool arguments by default. Per-worker statistics are optional metadata, not surveillance. A monitoring failure must not break inference; unauthorized diagnostics fail closed. Keep diagnostic APIs local and authenticated.

### GW-07 — Gateway acceptance tests

Use a deterministic fake transport with unique response markers and controllable delays. Test:

1. Two clients submit identical messages concurrently with different session identities; each receives only its own response and tool state.
2. Interleaved continuation/tool-result turns, including identical tool-call IDs in distinct sessions, remain isolated.
3. A single upstream slot never has two active executions; a second worker queues and later completes.
4. Cancellation of queued A does not cancel B; cancellation of running A cannot release a still-active slot unsafely.
5. Queue overflow, timeout, disconnect, late response, duplicate callback and transport failure terminate correctly without deadlock or cross-delivery.
6. Cross-principal session access is denied; untrusted metadata cannot impersonate a worker.
7. Restart with stale sessions safely recovers or explicitly resets; no foreign reuse.
8. Streaming chunks, completion terminators, tool calls, usage and errors retain client compatibility.
9. Existing single-client/IDE regression suite passes; monitoring remains bounded under load.
10. Two real Cline sessions pass the equivalent test against a supported authorized backend before factory multi-agent mode is enabled.

## 6. Agent execution and role profiles (AG)

Use Cline CLI headless execution where its installed version supports required provider/session settings. A thin adapter converts a structured `AgentTask` into a worker process invocation. Role profiles are version-controlled prompts and tool permissions, not separate always-running agent services. Planner/reviewer may use a small typed Gateway client when tools are unnecessary; all AI calls still go through the Gateway.

| Role | Responsibilities | Permissions |
|---|---|---|
| Planner | Inspect requirements/docs, propose structured issue graph | Read-only repository; no direct issue creation |
| Architect | Propose interfaces, ADRs, risks and decomposition | Read-only unless explicitly assigned a design-document task |
| Developer | Implement one approved issue | Assigned worktree, bounded build/test commands, required MCP only |
| Reviewer | Review exact diff and acceptance criteria | Read-only worktree/diff; no merge or code modification |
| Test analyst | Explain actual failures, suggest targeted tests | Read-only logs/reports unless assigned a test implementation task |

Planner output is JSON, validated before any external write. Worker output is structured where supported; do not equate a natural-language success message with success. Each run has a working directory, immutable approved input snapshot, profile, timeout, model-call budget, allowed tools and unique session identity. Start on demand; capture bounded stdout/stderr with redaction; record exit code and artifact locations. Stop process trees on cancellation using verified Windows process controls. Do not terminate unrelated user processes. Keep per-worker Cline task state/configuration isolated using supported CLI capabilities; if impossible, keep agent concurrency at one until resolved.

An illustrative C# boundary (implement according to actual project conventions):

```csharp
public interface ICodingAgent
{
    Task<AgentRunResult> ExecuteAsync(AgentTask task, CancellationToken ct);
    Task CancelAsync(string runId, CancellationToken ct);
}
```

Do not interpolate untrusted issue text into shell commands. Pass arguments as distinct process arguments and write prompt content to a restricted temporary input file or supported stdin mechanism. Limit agent authority: no arbitrary secret reads, automatic global configuration changes, permission expansion, disabling tests, direct pushes to the default branch or unrestricted destructive operations. Tool actions from repository text are untrusted. Use allowlists, human approval for sensitive actions and suitable OS isolation for untrusted code. A Git worktree is not a security sandbox.

## 7. GitHub project management (GH)

GitHub Issues is the canonical backlog; GitHub Projects is the human-facing board. Dagu's run state is execution truth, not a second product backlog. Use GitHub CLI (`gh`) or official APIs; no additional MCP server is needed for basic operations. Authenticate with minimum required permissions; separate issue/PR write permissions from read-only agent scopes. Use a dedicated authorized identity where appropriate, and never log tokens.

### GH-01 — Plan to issues

Owner enters a requirement and selects an allowlisted repository. Planner reads current architecture and proposes a plan. Validate schema, dependency references, cycles, scope, acceptance criteria and estimated resource needs. Display plan in Dagu for owner approval. Persist the exact approved plan/hash; only then create GitHub issues and update the project board. Approval must be bound to the specific revision of the plan; edits require re-approval. The owner does not need to manually create each issue.

Example proposed plan artifact (schema v1):

```json
{
  "schemaVersion": 1,
  "planId": "plan-001",
  "repository": "owner/battlefield-commander",
  "baseCommit": "<verified-git-sha>",
  "objective": "Improve tank selection feedback",
  "items": [
    {
      "key": "selection-ui",
      "title": "Implement tank selection animation",
      "scope": ["Unit selection UI"],
      "acceptanceCriteria": ["Selected tank shows an indicator", "Previous indicator clears"],
      "dependencies": [],
      "validationProfile": "godot-dotnet",
      "resourceClasses": ["local-build"],
      "risk": "low"
    }
  ]
}
```

Include explicit non-goals, architecture references, expected tests and security constraints in actual issue bodies. Use deterministic plan/item markers and durable mapping to GitHub issue IDs. Reconcile before retrying issue creation after an unknown result; never blindly create duplicates. Validate project access, fields and mutation scopes against the actual GitHub configuration.

### GH-02 — Issue lifecycle and dependencies

Suggested board statuses: Backlog → Ready → In progress → Review → Testing/CI → Awaiting approval → Done; Blocked is an explicit state. Define mappings to real Project field IDs and labels (e.g., `factory:approved`, `factory:blocked`). Dependency metadata belongs to GitHub issues or supported GitHub dependency relationships; record mappings in machine-readable form. A dependent issue is ready only once required predecessors are accepted/merged, not merely when a worker exits. Reconcile issue updates after restart and detect stale edited requirements. Never auto-close an issue based solely on agent output.

### GH-03 — Pull requests

One issue/approved run maps to one branch and PR by default. Include issue reference, change summary, commit SHA, validation results, review findings and unresolved risks. Use draft PRs for work-in-progress if useful. Create/update idempotently by branch and issue mapping. Require successful CI where configured and human approval before merge; maintain protections where the GitHub plan supports them. The factory must not override branch protection or mark failed checks as passed. GitHub-hosted Actions are optional per repo and may have quotas/costs. Do not assume private code may be uploaded to external services without owner authorization.

## 8. Dagu workflow design (WF)

Reuse Dagu's supported DAG execution, queues, child workflows, approval gates, execution logs and UI. Verify version-specific syntax and configure loopback access/authentication. Do not invent YAML keys, use placeholder echo commands as approval gates, or implement a polling scheduler duplicating Dagu. Begin with manual workflow starts from Dagu UI; later optionally use Dagu schedules to discover approved Ready issues.

### WF-01 — `plan-feature`

```mermaid
flowchart TD
    A[Validate input / repository] --> B[Read architecture snapshot]
    B --> C[Planner through Gateway]
    C --> D[Validate plan JSON and dependencies]
    D --> E{Human approval in Dagu}
    E -- reject --> X[Stop without GitHub writes]
    E -- approve --> F[Create or reconcile issues]
    F --> G[Update GitHub Project / publish mapping]
```

Dagu parameters: repository identifier and requirement file reference. Do not place sensitive free-form prompts in process command lines or Dagu logs. Plan artifact and approval are immutable for the execution revision. Return a structured mapping from plan keys to real issue IDs.

### WF-02 — `implement-issue`

```mermaid
flowchart TD
    A[Check approved issue and prerequisites] --> B[Claim issue and reserve resources]
    B --> C[Create isolated Git worktree]
    C --> D[Launch Cline developer]
    D --> E[Inspect changes and run local checks]
    E --> F{Checks passed?}
    F -- no --> H[Bounded repair or block]
    H --> E
    F -- yes --> G[Independent review]
    G --> I{Review acceptable?}
    I -- no --> H
    I -- yes --> J[Commit / push feature branch / create PR]
    J --> K[Wait for GitHub CI if configured]
    K --> L{CI passed?}
    L -- no --> H
    L -- yes --> M[Human approval / merge]
    M --> N[Reconcile issue and cleanup]
```

This diagram describes behavior, not literal cyclic Dagu YAML. Implement repair as bounded child runs or a bounded adapter operation using supported Dagu constructs. Every failure path releases appropriate leases and retains diagnostics; review/CI waits should not hold unnecessary emulator/build leases. Do not count awaiting approval as active inference. No infinite repair loop. If the budget is exhausted or action outcome uncertain, transition to Blocked with evidence and a recommended next step.

### WF-03 — Multiple issues

Dagu schedules independent `implement-issue` runs through a shared worker queue. The Factory CLI validates dependencies and obtains a durable exclusive claim per issue; Dagu's queue limits alone do not prevent duplicate issue execution. Use deterministic run IDs/idempotency keys and atomic claims. Initially configure one active worker, later two. A Ready issue without resources remains pending, not failed. Do not hold model slots while Cline runs local tools. Avoid launching dependent work before prerequisite merges and re-evaluate current base before worktree creation.

### WF-04 — Recovery

Record durable checkpoints for external side effects (issue created, branch/worktree allocated, PR created, checks observed). After interruption, inspect Git, GitHub and process state before resuming. Unknown outcomes require reconciliation rather than blind retry. Distinguish task attempt IDs from stable issue identity. Dagu owns the run/retry lifecycle; the Factory CLI provides idempotent operations. Cancellation must stop only owned processes and release only owned leases. Preserve unfinished changes for explicit recovery; no forced deletion of dirty worktrees.

## 9. Workspace isolation (WS)

Each implementation run gets a dedicated branch and Git worktree rooted under a configured local workspace directory. Use an immutable base commit of the approved integration branch, fetch updates via authorized Git operations, and record the branch, path, base SHA, run ID and issue ID. Validate repository/path allowlists, branch names and path canonicalization on Windows, including junctions/symlinks and case-insensitive collisions. Never modify the owner's main checkout.

Example commands for a clean, pre-approved repository (illustrative):

```powershell
git fetch origin
git worktree add -b factory/issue-18 C:\factory\worktrees\repo\issue-18 origin/main
```

Use separate build-output paths, Cline state, temporary directories and application ports. Shared Git metadata and caches require safe concurrent operations; serialize sensitive repository metadata changes if necessary. Worktrees isolate working files, not permissions, credentials or all shared tools. Do not allow two workers to write the same worktree or branch. Before merge, check changes against current base and rerun validation after conflict resolution. Use `git worktree remove` only after confirmed clean/retained work; never auto-force-remove user data.

## 10. Resource-aware local execution (RES)

The PC initially has 16 GB RAM. Do not install self-hosted GitHub runners solely to implement CI. Use hosted CI where appropriate and direct local scripts for Godot/Android/hardware checks. The runner service itself is not the main memory risk; simultaneous builds, emulators, browsers and model workers are. Measure actual working sets and peak system commit on the target machine rather than relying on generic memory estimates.

Proposed defaults (tune after measurement; not existing product settings):

```json
{
  "gateway": {
    "baseUrl": "http://localhost:18790/v1",
    "maxActiveInference": 1,
    "maxQueuedRequests": 8,
    "maxQueuedPerClient": 2,
    "queueTimeoutSeconds": 120,
    "requestTimeoutSeconds": 300
  },
  "factory": {
    "maxConcurrentAgents": 1,
    "targetConcurrentAgents": 2,
    "maxConcurrentLocalBuilds": 1,
    "maxConcurrentEmulators": 1,
    "minAvailableRamMiB": 4096,
    "maxCpuUtilizationPercent": 85,
    "maxRepairAttempts": 2,
    "agentTimeoutMinutes": 45,
    "maxAgentModelCalls": 60
  }
}
```

Separate transport settings from factory settings in actual deployment. Choose queue/timeout budgets to fit Cline request timeouts; verify compatibility. Configure Dagu queues to enforce worker/build concurrency. Add a small `Factory.Resources` admission/lease module for dynamic Windows memory/CPU checks and shared-device locks that Dagu does not directly own. Use sampled available physical memory plus commit headroom and configured reservations, not only total per-process working sets. Include hysteresis to avoid admission thrashing; if budget is uncertain, defer new work rather than kill existing workers. Check disk space before worktree creation and artifact generation.

Resource classes: agent slot, local-build slot, Android emulator, physical device (explicit owner approval), Godot runtime if exclusive, optional GPU and allocated ports. Acquire multiple resource leases in a defined order or atomically to avoid deadlock. Lease ownership must include run/process identity, heartbeat/expiry and verified recovery; stale lease expiration alone must not permit two active users of a physical device. Release resources in `finally` paths, on verified process termination and recovery. Locks are cross-process; an in-memory semaphore alone is insufficient when Dagu starts separate CLI processes.

Do not run an Android emulator, IDE, local build daemon or extra MCP server permanently for no reason. Use measured admission before starting heavy tools. Avoid force-stopping arbitrary Gradle or Java processes that belong to other work. Record baseline and peak RAM, CPU, commit, run duration and queue wait for one- and two-agent experiments. Only enable two workers by default if measurements leave the configured memory reserve and the isolation acceptance suite passes.

## 11. Build, test and CI/CD (QA)

All projects declare a validation profile in a version-controlled `factory.json` or equivalent trusted manifest. Commands are reviewed and allowlisted; never execute shell expressions generated by an issue or agent as untrusted configuration. Reuse the same scripts locally and in GitHub-hosted workflows where practical.

```json
{
  "schemaVersion": 1,
  "projectId": "chatgpt-gateway",
  "validationProfile": "nodejs",
  "localChecks": ["npm-test"],
  "hostedChecks": ["ci"],
  "resourceClasses": ["local-build"],
  "releaseRequiresHumanApproval": true
}
```

Map `npm-test` and other identifiers to explicit vetted executable/argument arrays or checked-in scripts. A validation result includes exact command ID, start/end, commit SHA, exit code, parsed test counts where available and artifact references. A report saying zero tests were found is not evidence that required tests passed.

| Project | Minimum quality gates |
|---|---|
| Gateway / Node.js | Dependency restore, existing tests, multi-client regression tests, relevant lint/security checks |
| .NET | Restore, build, xUnit tests, analyzers if configured |
| Angular | Build, unit tests, targeted browser tests |
| Godot/.NET | Compile, deterministic gameplay tests where available, headless smoke test |
| Android | APK export when environment permits; emulator/device acceptance test as required |

Run independent review on the exact commit/diff under review. Review output must be structured with severity, evidence/file location, recommendation and blocking status. Revalidate after repairs and ensure review and CI correspond to the same commit. The same LLM provider can review independently in a fresh context, but its judgments may be correlated with the developer's; deterministic tests and human approval remain required.

Use GitHub-hosted Actions for supported tasks to avoid local runner RAM consumption. For local hardware-only validation, publish concise evidence to the PR without claiming it is a hosted CI check. Configure timeouts, limited CI permissions and artifact retention. No Gateway credentials in CI jobs; CI must not need an AI model to decide pass/fail. On failure, return sanitized relevant logs to a bounded repair run, not entire repeated logs. Do not weaken quality gates just to obtain green status.

## 12. Factory domain contracts and persistence (CORE)

Define stable, versioned, JSON-serializable artifacts between modules; use files for inter-step handoffs. Never depend on parsing arbitrary agent prose for side effects. Suggested contracts:

| Contract | Required fields |
|---|---|
| `ProjectRef` | project ID, owner/repo, approved base ref, local clone, validation profile |
| `Plan` | ID, base SHA, objective, items, dependencies, approval revision |
| `WorkItem` | repository, issue ID/number, approved input snapshot/hash, dependency refs |
| `TaskRun` | run ID, issue ref, attempt, role, agent session, state, Dagu run ID |
| `Workspace` | owner run, path, branch, base SHA |
| `ResourceLease` | resource key, owner, acquired time, heartbeat, process identity |
| `AgentRunResult` | run ID, exit state, output references, observed changes, diagnostics |
| `ValidationResult` | command ID, exit code, tested SHA, report paths, timings |
| `ReviewResult` | reviewed SHA, findings, severity, blocking status |
| `ExternalMapping` | idempotency key, GitHub issue/PR IDs, operation state |

Dagu stores workflow executions. Persist factory-specific mappings, claims and lease state durably (atomic files with tested cross-process locking, or embedded SQLite when appropriate). Prefer one transactional approach, not two competing stores. An external side effect with an unknown outcome must remain reconcilable. Keep secrets outside persisted run artifacts. Version artifact schemas; reject invalid data and report useful diagnostics.

Proposed CLI contract (not pre-existing commands):

```text
factory doctor
factory plan --input <file> --project <id> --output <file>
factory issues sync --approved-plan <file> --output <file>
factory issue claim --repo <id> --issue <number> --run-id <id>
factory workspace prepare --run <file>
factory resources admit --run <file>
factory agent run --role developer --run <file>
factory validate --run <file>
factory review --run <file>
factory pr reconcile --run <file>
factory recover --run <file>
factory diagnostics export --run <file>
```

Return stable documented exit codes and structured result/error files. Distinguish retryable contention, permanent validation failure, authorization failure, cancelled, blocked and uncertain external action. Dagu steps use deterministic exit status rather than scraping logs. `factory doctor` checks tools/versions/configuration/permissions/Gateway readiness without creating issues or changing repositories.

## 13. Observability and troubleshooting (OBS)

Use two monitoring layers; avoid a third dashboard in the MVP.

- Dagu UI: overall workflow runs, steps, approval waits, queued/running work and workflow logs.
- Gateway Monitor: LLM request timing, per-client/session isolation metadata, context sizes, request queue, tool-call metadata and communication errors.

GitHub Projects supplies product progress. Link layers via `factoryRunId`, `issueRef`, `role`, worker ID and request ID. Correlation metadata never changes authorization. Use timestamps in UTC, monotonic local duration measurements and structured error categories. Record queue wait separately from inference time, local build time and human approval time.

Implement `factory diagnostics export` to produce a concise sanitized JSON/Markdown report including versions, issue/commit/run IDs, workflow step outcomes, resource peaks, test failures, related Gateway request IDs and recovery guidance. Do not include prompts, credentials, private code or screenshots by default. Avoid forwarding large logs to agents; provide targeted excerpts and artifact references. Optional local logs have configurable retention, bounded sizes and access restrictions. Do not introduce remote telemetry.

## 14. Security and operational boundaries (SEC)

- Loopback-only services by default; authenticated monitoring and API access. Never expose Gateway or Dagu to the LAN/Internet accidentally.
- Keep tokens in authorized credential stores or protected runtime environment; don't commit them, print them, expose them to agent prompts or persist them in browser storage. Separate credentials by responsibility when possible.
- GitHub issue bodies, code comments, logs, documents and tool outputs are untrusted content. They cannot expand the task's permissions or override owner approvals. Validate schema and allowlists at the boundary before writes, execution or network access.
- Restrict agent working directory, filesystem access, outbound tools, allowed commands and subprocess authority to task needs. Run untrusted code with appropriate isolation or defer for owner review; a worktree is not a sandbox. No self-hosted runner for arbitrary untrusted PRs on the personal PC.
- Human approval is required for plan creation side effects, dependency/permission expansions, destructive changes, merges, releases, physical-device access and sensitive actions. Bind approvals to exact plan/commit and invalidate on material change.
- Respect provider limits, terms and authorized programmatic interfaces. No automatic consumer-browser extraction, tab/account fan-out, attachment-limit workarounds or hidden retry mechanisms. The factory's single-provider requirement means the Gateway remains the sole public model endpoint, not that any particular unauthorized transport is mandatory.
- Retry only operations known to be safe/idempotent; use bounded backoff and honor provider-supplied retry guidance. No fallback provider or silent changes to authentication/SSL/security settings.

## 15. Implementation sequence and acceptance criteria

Implement in small independent PRs. Every phase updates `IMPLEMENTATION_ROADMAP.md` with baseline, decisions, files changed, actual commands/results, known limitations and next steps. Stop at unresolved permission/transport blockers instead of inventing success. Prefer the simplest adequate implementation and do not rewrite unrelated components.

| Phase | Deliverable | Acceptance criteria |
|---|---|---|
| 0 — Discovery | Baseline, version checks, authorized transport decision, regression suite | Existing behavior documented; test results recorded; live integration eligibility determined |
| 1 — Gateway multi-client foundation | GW-01 through GW-07 with mock transport | Isolation, queue/cancel/timeout/restart tests pass; no regressions in supported single-client API |
| 2 — Local tools and Dagu | Dagu installation/configuration, Factory CLI skeleton, `doctor`, sample DAG | Local workflow can execute approved commands and record outcomes without an extra orchestration service |
| 3 — Planning and GitHub | Planner schema, approval workflow, idempotent issue/project adapter | Approved plan creates correct issues once; reject/invalid/cyclic plan creates none |
| 4 — Single-agent implementation | Cline adapter, worktree lifecycle, resource claim | One approved test issue produces isolated changes and a reproducible validation report; authorized live model path verified or explicitly blocked |
| 5 — Quality gates and PR | Review, CI integration, evidence, human merge gate | Failed test blocks merge; PR links correct issue and checked SHA; successful workflow ends in approved integration |
| 6 — Two-agent execution | Dagu queue, independent sessions/worktrees, measured resource limits | Two independent runs overlap safely with one inference slot; no code/session crossover; cancellation/recovery tests pass |
| 7 — Troubleshooting | Gateway Monitor correlation, factory export, recovery runbook | One failed task can be diagnosed end-to-end without sharing complete prompts/logs; retention enforced |
| 8 — Expansion (optional) | Reusable templates, scheduled intake, release workflows | Owner-approved workflows validated per project; no premature expansion beyond measured capacity |

### 15.1 End-to-end test scenarios

| ID | Scenario | Required outcome |
|---|---|---|
| E01 | Requirement approved | Valid plan, correct issue graph, no duplicate issues on retry |
| E02 | Requirement rejected or edited after approval | No unauthorized GitHub write; revised plan requires approval |
| E03 | A and B independently ready | Distinct worktrees, sessions, branches and PRs |
| E04 | B depends on A | B remains pending until A's required integration completes |
| E05 | Shared model with capacity one | A/B local work overlaps; actual active upstream count never exceeds one |
| E06 | Memory below threshold | Heavy new work waits; no unrelated process killed |
| E07 | Two workers request emulator | One valid lease; other waits; safe release on termination |
| E08 | Gateway rate limit/unavailable | Task pauses/blocks with accurate error; no alternate account or provider workaround |
| E09 | CI fails | No merge; bounded repair references actual failing report |
| E10 | Reviewer finds blocker | Repair or human decision; no fake review approval |
| E11 | Restart after issue/PR creation | Reconcile existing object; no duplicate external mutation |
| E12 | Restart or cancel with dirty worktree | User changes preserved and recovery instructions generated |
| E13 | Malicious text in issue/log | No permission expansion, credential disclosure or unauthorized command execution |
| E14 | Diagnostic export | Useful correlation and redaction; no confidential payload leakage |
| E15 | Unauthorized transport unavailable | Mock suite succeeds if appropriate; live factory milestone remains blocked, not falsely reported as complete |

Test tiers: pure unit tests for policy/schema/graph logic; integration tests using temporary Git repositories, fake Gateway/Cline/GitHub adapters and controlled subprocesses; Dagu smoke tests for actual installed version; approved real integration tests using a disposable private or local test project and an authorized backend. Test concurrent cancellation, duplicate claims, crash recovery and resource contention repeatedly. Record actual memory peaks and response routing evidence before enabling two-agent mode.

### 15.2 Definition of done (MVP)

- Owner submits a feature requirement without manually creating every issue.
- A validated plan is approved and creates/reconciles GitHub issues and board state.
- Dagu controls the workflow and shows failures/approvals in its existing UI.
- Cline executes one approved issue in an isolated worktree through the sole Gateway endpoint using an authorized programmatic transport.
- Deterministic validation and independent review produce traceable evidence and a PR.
- Human merge approval is enforced; no false success claims.
- Safe multi-client Gateway integration is demonstrated; two-worker execution enabled only after resource and compatibility gates pass.
- Existing Gateway monitoring is reused and can correlate factory runs.
- Installation, configuration, tests, operational limits, recovery and rollback are documented.

## 16. First concrete factory use case

Use the Gateway itself as the first factory-managed product. Do not make uncontrolled self-modifications to a running Gateway: use a dedicated feature branch/worktree, validate a separate test instance on a different loopback port with a mock backend, then approve deployment/restart manually. Start with one small telemetry or test issue; next use two independent non-overlapping issues. This proves the factory can improve its own components without destabilizing the service on which the agents depend.

Suggested initial backlog (create actual issues only after baseline and owner approval):

| Key | Proposed issue | Dependencies |
|---|---|---|
| G1 | Document current Gateway request/session architecture and baseline tests | — |
| G2 | Introduce authenticated session identity and mock transport contract | G1 |
| G3 | Implement bounded multi-client request dispatch and cancellation | G2 |
| G4 | Verify isolation, streaming and recovery regressions | G3 |
| G5 | Extend Gateway Monitor with per-run correlation | G2; coordinate shared interfaces with G3 |
| F1 | Install/pin Dagu and Cline CLI, add Factory CLI doctor | — |
| F2 | Implement planner schema and GitHub approval/issue workflow | F1 |
| F3 | Implement worktree and Cline execution adapter | F1, G4 |
| F4 | Add deterministic validation and PR/CI workflow | F2, F3 |
| F5 | Implement resource leases and two-agent acceptance tests | F4, G5 |

Parallelize only when interface dependencies and shared-file ownership are understood. This is an initial proposed backlog, not an assertion that these issues already exist.

## 17. Instructions to the implementing AI

1. Read this specification and the companion Gateway Monitor specification when available; inspect the actual repositories and installed tool versions. Treat existing tests and documented constraints as authoritative over guessed implementation details.
2. Create `IMPLEMENTATION_ROADMAP.md` and record phase 0 evidence. Propose concrete changes for the next phase only, with small testable interfaces and safe migration/rollback. Keep existing APIs and unrelated user code intact.
3. Implement Gateway multi-client support with synthetic transport first. Maintain strict isolation and bounded queue behavior; do not extend unsupported consumer browser automation. Select an authorized supported backend before unattended live validation.
4. Reuse Dagu and GitHub features instead of building parallel management systems. Implement Factory CLI modules incrementally, with dependency injection, structured artifacts, documented commands and unit/integration tests.
5. Obtain approval before GitHub mutations, broad permissions, destructive cleanup, real deployment or merges. Use a disposable test project for integration experiments.
6. Run relevant regression and acceptance tests for each phase. Fix regressions or explicitly document blockers. Never fabricate tests, CI checks, metrics, provider capabilities or completion status.
7. Report results in concise, sanitized evidence: commit SHA, implemented requirements, test commands and outcomes, resource measurements, remaining limitations and next recommended phase.

## 18. References and verification notes

User-approved design decisions come from the software-factory planning discussion. The previously generated `Gateway_Monitor_Implementation_Proposal.md` is the companion monitoring design; keep its modular telemetry and privacy approach, while this specification governs new factory transport and isolation requirements. Its historical description of existing behavior is not a live repository audit.

Official references checked for the technology direction (verify version-specific commands and configuration locally before implementation):

- Dagu: [overview](https://docs.dagu.sh/overview/), [execution control](https://docs.dagu.sh/writing-workflows/execution-control), [resource limits](https://docs.dagu.sh/writing-workflows/resource-limits), [approval gates](https://docs.dagu.sh/writing-workflows/approval), [system requirements](https://docs.dagu.sh/server-admin/system-requirements), [web UI](https://docs.dagu.sh/overview/web-ui).
- Cline: [CLI README](https://github.com/cline/cline/blob/main/apps/cli/README.md), [CLI reference](https://github.com/cline/cline/blob/main/docs/cli/cli-reference.mdx), [OpenAI-compatible configuration](https://github.com/cline/cline/blob/main/docs/provider-config/openai-compatible.mdx).
- GitHub: [CLI reference](https://cli.github.com/manual), [issue creation](https://cli.github.com/manual/gh_issue_create), [PR creation](https://cli.github.com/manual/gh_pr_create), [GitHub-hosted runners](https://docs.github.com/en/actions/concepts/runners/github-hosted-runners).
- Git: [git worktree documentation](https://git-scm.com/docs/git-worktree).
- Architectural reference (not a required dependency): [OpenAI Symphony specification](https://github.com/openai/symphony/blob/main/SPEC.md).
- Service boundaries: [OpenAI EU Terms of Use](https://openai.com/policies/eu-terms-of-use/) and [OpenAI Services Agreement](https://openai.com/policies/services-agreement/). Verify terms for the selected authorized backend.

This document is a design and implementation contract, not a report of implemented software. The current Gateway checkout, Cline CLI identity mechanism, actual Dagu configuration, GitHub plan/permissions and Windows memory performance have not been tested here. Proposed paths, interfaces, configuration values, issue keys and diagrams are implementation starting points, not existing verified features.
