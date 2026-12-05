# Software Factory implementation roadmap

Specification: [Software Factory Architecture and Implementation Specification](docs/Software_Factory_Architecture_and_Implementation_Specification.md). The factory and Gateway are separate repositories.

## Dagu project management

| Milestone | Result |
|---|---|
| Native project forms and approvals | Implemented creation, import, local registration, listing and approved configuration. Dagu shows a preview before any provisioning or registry update. |
| Technology and validation | Added seven version-controlled profiles and scaffold-aware gates with explicit skip evidence. The Custom form selects from trusted presets. |
| Recovery and selector refresh | The authenticated Dagu 2.27.0 fixture proved that one running server accepts the new project immediately after registration. It recovered a lost remote creation response under the original approval without a duplicate, and verified that a running goal retained its configuration snapshot. |
| Disposable Android project | The fixture registered a private Godot Android project on a non-default branch against a local bare remote and verified import, duplication guards, cancellation and listing. No live GitHub creation was required by the fixture. |

The browser acceptance run submitted and approved a disposable private Godot Android project, opened its Markdown preview in Dagu, and verified the project in the refreshed goal selector. The live authenticated Dagu service loaded the workflow definitions without restarting and its read-only project listing succeeded. See the [operator guide and browser checks](docs/Project_Management_Operations.md).

## Goal-driven orchestration roadmap

The [Phase 1 assessment](docs/Goal_Driven_Orchestration_Phase_1.md) established the root-run architecture. The [goal-driven operations guide](docs/Goal_Driven_Factory_Operations.md) documents the implementation and the operator workflow.

| Phase | Status | Verified result |
|---|---|---|
| 1 — Assessment and design | Approved | Inspected all three checkouts and the installed Dagu 2.27.0 runtime. The release supports typed goal input, persistent root waits and stable enqueue IDs. |
| 2 — Registry and intake | Implemented | Registered the disposable smoke project and resolved its real GitHub base. The fixture validated multiline native start input, a non-main branch, tracked documentation and preservation of a dirty local checkout. |
| 3 — Planning and approval | Implemented | Native actions verified revision, rejection, approval binding and zero issue writes before approval. Deterministic planning and supervised fallback for an unavailable Gateway passed. Live unattended planning requires a separately verified backend. |
| 4 — Issues and scheduling | Implemented | Simulated GitHub issue writes recovered a lost reply during a batch without duplication. The actual Dagu queue admitted stable root runs and processed three dependent tickets in order. |
| 5 — Interactive IDE integration | Implemented | Ticket manifests generated the profile, base, plan, worktree and Cline prompt. The fixture verified persistent worker reservation and the existing worker regressions verify one-agent admission. The live horse run has yet to reach VS Code. |
| 6 — Quality and publication | Implemented | Quality gate rejection and bounded correction passed in the interactive suite. The goal fixture verified manual acceptance, explicit publication, and that each dependent ticket used its predecessor's verified integrated base. |
| 7 — Recovery and live verification | Implemented, live run awaiting operator | Restart recovery passed while an IDE worker action was pending. Checked the live scheduled reconciler and the horse goal in the existing Dagu service. The horse goal awaits supervised planning and proposal approval. |

Dagu owns runtime waits, approval history and scheduling. The Factory stores registered projects, goal decisions, immutable proposal revisions and stable ticket manifests under the local state root. GitHub issue and PR identities are persisted individually. The reconciler verifies the merge and rejects unexplained target changes before starting dependents. The latest scheduled run exposes project, goal, worker and gate status in its artifacts.

Regression verification on Windows used the Factory Release build, Dagu 2.27.0 definition validation, the goal-driven and issue-driven Factory fixtures, the Gateway capability fixture, plan revision and authenticated Dagu approval fixtures, and the Dagu mock Gateway smoke. The Gateway suite passed 69 of 69 tests with loopback access. The live Gateway reported interactive readiness and no unattended execution readiness. The smoke repository had no horse issue at the planning gate.

## Interactive IDE worker roadmap

The [Phase A assessment and proposed design](docs/Interactive_IDE_Worker_Phase_A.md) is the current plan for the interactive workflow. This roadmap uses the existing Gateway and Dagu foundation. Earlier numbered phases below retain the evidence from the previous design.

| Phase | Status | Exit criteria |
|---|---|---|
| A — Assessment and design | Complete and approved | Current implementation, gaps, design decisions, proposed workflow, files and acceptance criteria recorded. Gateway 69/69, Factory Release build, readiness fixtures, Dagu smoke and Dagu approval regressions passed. |
| B — Interactive worker foundation | Implemented, fixture verified | IDE discovery and mode-specific preflight, structured Cline handoff, and isolated Git worktrees. Temporary repositories verify that existing uncommitted files survive. |
| C — Workflow integration | Implemented, local Dagu verified | Dagu 2.27.0 runs plan revisions and native approval/rejection. Local fixtures verify keyless mock planning, durable outcome/restart handling, one-worker admission and memory deferral. |
| D — Quality and PR | Implemented, fixture verified | The real Dagu workflow records a failed gate, rewinds to a correction handoff and resumes through final approval. Publication guards and replay were verified with simulated GitHub. |
| E — Windows validation and operation | Automated validation complete, live acceptance blocked | The Windows runbook, all 69 Gateway regressions, the existing Factory suites and the new IDE/Dagu fixture passed. Live Cline/provider and GitHub acceptance remain pending. |

Read the [Windows workflow runbook](docs/Interactive_IDE_Worker_Operations.md) for setup and live acceptance. After the Gateway restart, Factory doctor reported interactive readiness and discovered VS Code and Cline. Live keyless Gateway checks verified a scoped SSE reply with token estimates and a function-call round trip with a synthetic tool. The retry returned a validated tool call in 12.8 seconds, reused the same ChatGPT conversation for its result, and returned the final reply in 55.6 seconds. Both diagnostic sessions were closed.

GitHub CLI authenticated successfully and the operator approved the disposable smoke-test repository and issue. Dagu persisted the plan, resumed after exact-digest approval, and prepared an isolated worktree. The fixed 4,096 MiB memory threshold was subsequently removed at the operator's request. The Factory opened the approved worktree in VS Code with 3,661 MiB available. Memory measurements remain diagnostic, and the single-worker reservation and human approval gates still apply. The operator submitted the Cline candidate, Dagu passed the overview acceptance gate, and the Factory completed publication after final approval. The issue update and [PR #2](https://github.com/badiibayoudh/softwarefactory-smoke-test/pull/2) were verified on GitHub. This live run used the original approval forms. The updated workflows capture the clean worktree commit and bind approvals to Dagu step outputs. The isolated Dagu fixtures passed plan revision, rejection, edited-plan detection, correction, and explicit publication without manual SHA input.

## Earlier foundation milestones

| Phase | Status | Evidence |
|---|---|---|
| 0 — Discovery | Verified | [Baseline](docs/BASELINE.md), 55 Gateway tests passed. Existing HTTP multiplexing is verified and legacy browser transcript matching has no authenticated owner. |
| 1 — Gateway foundation | Verified with mock transport and injected provider responses | Gateway `main` at `037aada`, 63/63 Gateway tests, including all 55 baseline tests. See verification below. |
| 2 — Local tools and Dagu | Local infrastructure verified | `codex/software-factory`, .NET build with zero warnings/errors, real Windows Dagu workflow, loopback authentication check and resource preflight. |
| 3 — Planning and GitHub | Local plan and approval verified | Strict schema, dependency order, exact-revision approval, and native Dagu rejection. Live planner and GitHub issue/Project reconciliation await authorized access. |
| 4 — Single-agent implementation | Pending | Cline CLI flags inspected. Headless completion, config/state separation, Windows cancellation, durable worktree lifecycle and authorized provider need acceptance. |
| 5 — Quality gates and PR | Pending | Exact-commit validation, independent review, hosted CI, draft PR evidence and approval to merge. |
| 6 — Two-agent execution | Pending | Two independent runs, resource leases and measured peaks. One upstream inference slot already covered by HTTP fixtures. |
| 7 — Troubleshooting | Partial | Gateway events include role, opaque run/session tags, tool IDs and queue/provider timing. Factory cross-layer diagnostic export and recovery runbook remain pending. |
| 8 — Expansion | Deferred | Project templates, schedules and release workflows follow the verified MVP. |

## Phase 1 evidence and decisions

- Gateway base `4d6cda4d576075ac5637b04da597316a3e3b0987`. Files are `communication/factory-{config,gateway,protocol,transport}.mjs`, Gateway server wiring, existing monitor and dashboard extensions, and `test/factory-gateway.test.mjs`. The existing interactive startup remains the default. Factory mode uses the same client-facing OpenAI contract on its own loopback process.
- `node --test --test-reporter=dot` passed **61/61** using isolated loopback listeners. Two authenticated clients with identical prompts and tools received independent responses and distinct Gateway tool IDs. Tests rejected foreign/replayed-in-one-history calls and cancellation, verified overload, queue and processing timeouts, client disconnect, stream usage, restart reset and observability privacy. An active request retained the slot through cancellation until the transport settled.
- The OpenAI Chat Completions adapter was verified with injected HTTP/SSE responses, not a real account. It keeps a durable private checkpoint for an unconfirmed request and fails closed on restart until reconciled. One inference slot is the configured and exercised limit. No provider fallback or automatic retry.
- Gateway `main` now supports administrator-issued, expiring worker sessions alongside optional startup profiles. Tests verify that a worker cannot provision or revoke another worker and that revocation and expiry retain in-flight capacity until safe release. The Cline adapter still needs to consume this lifecycle API. Revert to interactive startup by omitting factory transport configuration on the interactive instance. Do not point factory workers at the legacy browser transport.

- On 2026-11-27, all local and fork branch tips were verified as ancestors of Gateway `main`. The serial `node --test --test-concurrency=1 --test-reporter=spec` suite passed **63/63** after adding temporary worker provisioning.

## Phase 2 and Phase 3 evidence

- Installed Node 24.22.3, npm 11.19.1, Git 2.56.1.windows.1, .NET SDKs 10.0.404 and 11.0.100, and PowerShell 7.6.9 were observed. Pinned local tools verified at Dagu **2.27.0**, GitHub CLI **2.106.0**, and Cline CLI **3.0.76**. Dagu and gh official archive SHA-256 digests were verified. No service or global PATH change.
- `dotnet build src/Factory.Cli -c Release --nologo` succeeded with zero warnings/errors. `scripts/Test-Factory.ps1` validated and ran the genuine Dagu workflow against the mock Gateway. Both steps succeeded. Its negative check rejected a non-loopback URL. Dagu's environment allowlist was necessary for Windows command resolution.
- A temporary Dagu server bound to **127.0.0.1** only and returned **401** for an unauthenticated workflows request. `scripts/Test-Plan.ps1` passed local plan checks and observed the native Dagu waiting state. `scripts/Test-Approval.ps1` passed authenticated approval/resume, rejection and edited-revision rejection using an isolated local server.
- `factory resources check` sampled **2,198 MiB available physical RAM**, **17,968 MiB commit headroom**, and **34,380 MiB system commit peak**. It returned `memory_deferred` against the configured **4,096 MiB** floor. This sample is not a worker peak benchmark. Headless agent and two-worker runs were deferred.
- Cline `--help` and `auth --help` advertise NDJSON, timeouts, config and data directories, and a custom compatible base URL. Headless state isolation and cancellation behavior remain unverified. `gh auth status --hostname github.com` exited 1. No external changes or real model API calls were made.

## Integration gates

Live unattended validation requires authorization for the chosen backend and model, any credentials required by that backend, and an approved disposable GitHub repo and Project with a logged-in `gh` identity. Keep the heavy-worker gate in place until the Windows host has sufficient headroom. The next slice is to verify an isolated Cline worker against the supported Gateway and connect the native Dagu approval gate to an idempotent GitHub issue reconciliation adapter.

## Unified Gateway revision — 2026-11-27

The [architecture revision](docs/Gateway_Architecture_Revision.md) supersedes the earlier separate factory transport design. The default interactive browser now shares the same authenticated registry, bounded queue, request ownership, deadlines, cancellation and tool validation with optional programmatic adapters. The shared Gateway can run without an upstream API credential. Two independent interactive clients are supported with separate local keys and an updated extension.

The Factory CLI consumes the versioned capabilities endpoint. The Windows smoke DAG verifies its mock credential through Dagu's secret environment provider. The readiness contract tests exercise an interactive connection, missing credentials, an unverified adapter, and a simulated verified response from an unfamiliar adapter ID. Simulated results establish the readiness decision logic only. Live Cline/Continue and authorized provider tests remain separate.

The next factory execution phase can use an authorized local or hosted backend that implements the Gateway contract. The existing GitHub authorization and measured resource gates for external mutations and concurrent worker runs still apply.

### Regression results

- Gateway baseline at `037aada` passed **63/63**. The unified implementation passed **69/69** with `node --test --test-concurrency=1 --test-reporter=spec`. The new checks cover scoped browser routing, foreign tool-call rejection, stale extension scripts, clean composer guards and attachment submission.
- The Windows .NET build completed with zero warnings and errors. The authenticated Dagu smoke and `Test-GatewayReadiness.ps1` passed. The mock, interactive and unverified states did not qualify for live unattended execution.
- Live provider and signed-in Cline/Continue verification remain open. No provider credential was configured for these tests.

### Browser HTTP capability

Browser capability discovery now exposes programmatic HTTP access, caller-specific request readiness and a separate unattended readiness gate. The Factory CLI supports explicit interactive checks. All 69 Gateway tests passed. Factory build, authenticated Dagu smoke and readiness contract fixtures passed. The browser path was exercised through the local extension fixture.

## Keyless local Gateway access — 2026-11-27

The Gateway API, Monitor, Factory readiness CLI and Dagu smoke now use the loopback endpoint without bearer keys. Independent clients use scoped session URLs. Dagu's separate web UI sign-in still covers human approvals.

The Gateway suite passed **69/69**. The Factory Release build completed with zero warnings and errors. The Dagu mock smoke and readiness fixtures passed, including keyless shared access and scoped URL checks. Plan validation and the Dagu approval, rejection and edited-revision tests passed. Live provider calls and signed-in IDE sessions were outside this verification.
