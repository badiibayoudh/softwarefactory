
# Software Factory architecture and Dagu execution map

[Project operations](Project_Management_Operations.md) · [Goal operations](Goal_Driven_Factory_Operations.md) · [IDE worker operations](Interactive_IDE_Worker_Operations.md) · [Implementation roadmap](../IMPLEMENTATION_ROADMAP.md)

## Architecture at a glance

### The core concepts

```mermaid
mindmap
  root((Software Factory))
    Project
      Registered checkout and GitHub repository
      Technology profile and project rules
    Goal
      Desired outcome and acceptance criteria
      Approved proposal revision
    Ticket
      One scoped work item
      GitHub issue and pinned starting commit
    Implementation
      Isolated worktree and supervised Cline session
      Reviewed candidate commit
    Delivery
      Quality evidence and draft pull request
      Human merge and Factory verification
```

### From intent to delivered change

```mermaid
flowchart LR
    Need["What should change?"] --> Goal["Goal<br/>Intent and acceptance criteria"]
    Goal --> Proposal["Proposal<br/>How to split the goal"]
    Proposal -->|operator approves scope| Tickets["Tickets<br/>Ordered, tracked work"]
    Tickets --> Candidate["Candidate<br/>Committed implementation"]
    Candidate --> Evidence["Evidence<br/>Checks and manual acceptance"]
    Evidence -->|operator authorizes publication| PR["Draft PR<br/>Reviewable change"]
    PR -->|human merge| Delivery["Verified delivery<br/>Merged change counts toward the goal"]
```

### Who decides, who acts, who records

```mermaid
flowchart LR
    subgraph Decide["Human decisions"]
        Operator["Review scope and evidence<br/>Supervise Cline"]
        Maintainer["Review and merge the PR"]
    end
    subgraph Act["Execution"]
        Dagu["Dagu coordinates steps and waits"]
        Factory["Factory CLI verifies state<br/>and applies approved operations"]
        Cline["Cline edits and runs tools"]
        Gateway["Gateway carries model traffic"]
    end
    subgraph Record["Authoritative records"]
        Actions["Dagu<br/>Runs and action history"]
        State["Factory state<br/>Snapshots, intent, and evidence"]
        GitHub["GitHub<br/>Issues, branches, PRs, and merges"]
    end
    Operator --> Dagu
    Operator --> Cline
    Dagu --> Factory
    Cline --> Gateway
    Dagu --> Actions
    Factory --> State
    Factory --> GitHub
    Maintainer --> GitHub
```

### Which decision unlocks which side effect

```mermaid
flowchart TB
    ProjectApproval["Approve project preview"] --> ProjectWrite["Create or import checkout<br/>or update registration"]
    GoalApproval["Approve goal proposal"] --> IssueWrite["Create the selected GitHub issues"]
    TicketApproval["Approve ticket plan"] --> Workspace["Prepare the ticket worktree and handoff"]
    WorkerOutcome["Confirm worker stopped and completed"] --> Quality["Record candidate and run validation"]
    PRApproval["Approve publication after validation"] --> PRWrite["Push reviewed commit and publish draft PR"]
    GitHubMerge["Human merges in GitHub"] --> Verify["Verify the merged result and advance the goal"]
```

### One goal can outlive several Dagu runs

```mermaid
flowchart TB
    Intake["Dagu goal-intake run"] --> Goal["Factory goal with approved tickets"]
    Intake --> IntakeDone["Intake can succeed once approved issues are created"]
    Goal --> First["Ticket A<br/>Independent interactive-ide root run"]
    First --> FirstPR["Ticket A draft PR<br/>Implementation run can succeed at publication"]
    FirstPR -->|human merges and Factory verifies| Second["Ticket B starts from the verified base<br/>Another interactive-ide root run"]
    Second --> SecondPR["Ticket B draft PR"]
    SecondPR -->|human merges and Factory verifies| GoalDone["Factory goal complete<br/>All approved tickets verified"]
    Ticks["Scheduled goal-reconcile runs"] -.-> First
    Ticks -.-> Second
    Ticks -.-> GoalDone
```

### Project configuration and approved work use different lifecycles

```mermaid
flowchart LR
    Registry["Current project registration"] -->|snapshot when a goal starts| A["Goal A<br/>Settings and target captured"]
    A --> ManifestA["Ticket manifest<br/>Pinned base, plan, and issue"]
    ManifestA --> WorkspaceA["Assigned worktree"]
    Registry -->|approved change| Updated["Updated registration"]
    Updated -->|snapshot for a later goal| B["Goal B<br/>New settings and target captured"]
    B --> ManifestB["Its own ticket manifest"]
    ManifestB --> WorkspaceB["Its own assigned worktree"]
```

### What depends on the model

```mermaid
flowchart LR
    Project["Project set-up and registry"] --> Deterministic["Factory CLI<br/>Filesystem, Git, and GitHub"]
    Approval["Approvals, scheduling, and validation"] --> Workflows["Dagu and Factory CLI<br/>Saved state and configured tools"]
    Publication["Publish or verify a merge"] --> Git["Git and GitHub"]
    Planning["Generate a plan with a model"] --> Gateway["ChatGPT Gateway"]
    Coding["Model-assisted coding"] --> Cline["Cline in VS Code"]
    Cline --> Gateway
    Gateway --> Backend["Configured model transport"]
```

## 1. System boundaries

```mermaid
flowchart LR
    Human["Operator"] -->|forms and approvals| Dagu["Dagu 2.27.0<br/>127.0.0.1:18791"]
    Dagu -->|YAML steps start local processes| Factory["Software Factory<br/>.NET CLI"]
    Factory -->|Git CLI| Disk["Registry, state, and Git worktrees"]
    Factory -->|Git and GitHub CLI| GitHub["GitHub<br/>repositories, issues, and PRs"]
    Factory -->|opens assigned worktree| VSCode["VS Code and Cline"]
    Human -->|starts and supervises coding| VSCode
    VSCode -->|OpenAI-compatible HTTP| Gateway["ChatGPT Gateway<br/>loopback :18790"]
    Factory -.->|readiness and optional verified unattended planning| Gateway
    Gateway <-->|extension transport| Browser["Signed-in ChatGPT browser"]
    VSCode -->|configured tools| MCP["Optional MCP servers"]
    Gateway -->|diagnostics| Monitor["Gateway Monitor"]
    Human -->|review and merge| GitHub
```

## 2. Startup and installed files

```mermaid
flowchart TB
    Yaml["Software Factory<br/>workflows/*.yaml"] --> Launcher["scripts/Start-Dagu.ps1"]
    Config["config/dagu.yaml"] --> Launcher
    Source["src/Factory.Cli"] -->|Release build| Dll["src/Factory.Cli/bin/Release/net10.0/factory.dll"]
    Profiles["config/technology-profiles/*.json"] -->|embedded resources| Dll
    Launcher -->|sets FACTORY_CLI_DLL and allowed environment| Dll
    Launcher -->|copies static workflow definitions| Runtime["LOCALAPPDATA/software-factory/dagu/factory-workflows"]
    Launcher -->|dotnet factory.dll project refresh| Selector["ProjectSelector"]
    Registry["LOCALAPPDATA/software-factory/state/projects"] --> Selector
    Selector -->|writes goal-intake and configure-project selectors| Runtime
    Launcher -->|"dagu start-all --config config/dagu.yaml --host 127.0.0.1 --port 18791"| Dagu["Dagu UI and scheduler<br/>built-in sign-in"]
    Runtime -->|Dagu reads generated definitions| Dagu
```

[Launcher](../scripts/Start-Dagu.ps1) · [Dagu settings](../config/dagu.yaml) · [Factory entry point](../src/Factory.Cli/Program.cs)

## 3. What a Dagu action actually runs

In the diagrams, `factory …` abbreviates the exact workflow command prefix below.

```yaml
run: dotnet "${env.FACTORY_CLI_DLL}" goal init
```

```mermaid
sequenceDiagram
    actor User
    participant Dagu as Dagu UI and scheduler
    participant YAML as Generated workflow YAML
    participant CLI as dotnet factory.dll
    participant State as Factory state and Dagu artifacts

    User->>Dagu: Start and submit typed parameters
    Dagu->>YAML: Resolve step parameters as environment values
    YAML->>CLI: Execute the literal run command
    CLI->>State: Persist records and write review artifacts
    CLI-->>Dagu: Write declared outputs through DAGU_OUTPUT_FILE
    Dagu-->>User: Wait at a human.task or approval block
    User->>Dagu: Submit a decision or feedback
    Dagu->>Dagu: Record the action and resume or rewind
    Dagu->>CLI: Run the next command with mapped outputs and DAG_RUN_ID
    CLI->>State: Check the approved revision before applying changes
```

| YAML construct | Executed by |
|---|---|
| `run:` | Local process such as `dotnet factory.dll goal publish` |
| `action: human.task` | Dagu form and persisted outputs |
| `approval:` | Dagu gate on an executed step |
| `push_back.rewind_to` | Dagu reruns from the specified step |
| `handler_on.failure` and `handler_on.abort` | Configured Factory synchronization command |

## 4. Create, register, list, and configure projects

```mermaid
flowchart TB
    Create["Start create-project<br/>source = create"] --> Preview
    Register["Start register-project<br/>source = import or local"] --> Preview
    Configure["Start configure-project<br/>source = configure"] --> Preview
    Preview["preview<br/>factory project preview"] --> Review["approve_change<br/>Dagu human.task"]
    Preview --> Artifacts["project-preview.md and project-change.json<br/>paths, account, branch, tools, settings, and diffs"]
    Review --> Apply["apply<br/>factory project apply<br/>binds preview digest and decision to run"]
    Apply --> Decision{"Decision"}
    Decision -->|cancel| Cancel["Save cancellation"]
    Decision -->|approve create| New["Verify GitHub account and name<br/>Create repo, stage README commit, push, set default branch"]
    Decision -->|approve import| Import["Verify remote ID and branch<br/>Clone into staging and move to destination"]
    Decision -->|approve local| Local["Verify checkout, origin, and branch<br/>Keep working files"]
    Decision -->|approve configure| Change["Compare prior registry digest<br/>Save settings for future goals"]
    New --> Save["Write verified project record"]
    Import --> Save
    Local --> Save
    Change --> Save
    Save --> Refresh["Refresh Dagu selectors"]
    Refresh --> Result["project-result.json"]

    List["Start list-projects"] --> ListStep["projects<br/>factory project list-details"]
    ListStep --> Catalog["registered-projects.json<br/>projects, tools, warnings, and available validation history"]
```

```mermaid
sequenceDiagram
    actor User
    participant Dagu
    participant Factory
    participant Git as Git and GitHub CLI
    participant Store as Project operation record

    User->>Dagu: Approve exact project preview
    Dagu->>Factory: project apply
    Factory->>Store: Save remote creation intent
    Factory->>Git: gh api POST user/repos
    alt GitHub confirms the approved repository
        Git-->>Factory: Repository ID and creation marker
    else Outcome uncertain
        Git-->>Factory: Creation result unavailable
        Factory-->>Dagu: Step fails with recovery message
        User->>Dagu: Retry apply on the same run
        Dagu->>Factory: project apply with original decision
        Factory->>Git: Read the same owner and repository name
        Git-->>Factory: Existing identity, visibility, and marker
    end
    Factory->>Store: Save verified repository and checkout commit
    Factory->>Git: Move verified staging checkout into place
    Factory->>Store: Save registry record and refresh result
```

```mermaid
flowchart LR
    Apply["project apply completes"] --> Register["projects/{id}.json"]
    Register --> Replace["ProjectSelector.Refresh<br/>replace generated YAML atomically"]
    Replace --> Watch["Running Dagu observes workflow change"]
    Watch --> Form["Reopen goal-intake or configure-project Start form"]
    Register --> Future["Future goal reads the updated project"]
    Snapshot["Existing goal snapshot in goal.json"] --> Existing["Its tickets retain their original configuration"]
```

[Create](../workflows/create-project.yaml) · [Register](../workflows/register-project.yaml) · [List](../workflows/list-projects.yaml) · [Configure](../workflows/configure-project.yaml) · [Provisioning code](../src/Factory.Cli/ProjectWorkflow.cs)

## 5. From a development goal to GitHub issues

```mermaid
flowchart TB
    Start["Start goal-intake<br/>project, objective, constraints, acceptance, priority"] --> Init["resolve<br/>factory goal init"]
    Init --> Snapshot["Snapshot registered project, verified branch SHA, and tracked context"]
    Snapshot --> Plan["prepare_proposal<br/>factory goal plan"]
    Plan --> Mode{"Planning mode"}
    Mode -->|interactive or unavailable unattended transport| Prompt["planning-prompt.md<br/>Use a supervised Gateway client"]
    Mode -->|gateway with verified unattended backend| Generated["Factory calls Gateway and saves generated JSON"]
    Prompt --> Input["planner_input<br/>Dagu human.task"]
    Generated -->|leave input blank to use generated JSON| Input
    Input --> Propose["proposal<br/>factory goal propose"]
    Propose --> Review["proposal_approval<br/>Dagu human.task"]
    Propose --> Art["proposal.md and proposal.json<br/>validated ticket graph and revision digest"]
    Review -->|Request changes and feedback| Plan
    Review -->|approve or reject| Publish["publish_issues<br/>factory goal publish"]
    Publish --> Decide{"Decision"}
    Decide -->|reject| Cancel["Save cancellation"]
    Decide -->|approve| Issues["Validate selected tickets and prerequisites<br/>Check approved base and create GitHub issues"]
    Issues --> Progress["goal-progress.json<br/>scheduled reconciler picks up the goal"]
    Abort["Dagu failure or abort handler"] --> Sync["factory goal sync"]
```

```mermaid
flowchart LR
    Selection["Selected tickets or all"] --> Dependencies{"Required prerequisites included?"}
    Dependencies -->|no| Block["Return a validation error"]
    Dependencies -->|yes| Intent["Persist issue intent for one ticket"]
    Intent --> Create["gh issue create<br/>approved issue Markdown and unique marker"]
    Create -->|confirmed| Save["Persist GitHub issue number and requirements fingerprint"]
    Create -->|uncertain| Retry["Next approved retry reads GitHub for the same marker"]
    Retry -->|matching issue| Save
    Retry -->|unconfirmed| Stop["Surface ambiguity for operator recovery"]
```

[Goal workflow](../workflows/goal-intake.yaml) · [Goal CLI](../src/Factory.Cli/GoalWorkflow.cs) · [Issue adapter](../src/Factory.Cli/GoalDelivery.cs)

## 6. Reconcile goals and queue implementation

```mermaid
flowchart TB
    Cron["goal-reconcile every minute<br/>one active reconciliation run"] --> CLI["reconcile<br/>factory goal reconcile"]
    CLI --> Inspect{"First unfinished ticket"}
    Inspect -->|no unfinished tickets| Complete["Goal completed"]
    Inspect -->|worker active| Track["Track implementation state"]
    Inspect -->|PR published| Merge{"Human merged the approved PR<br/>and required issue closure is confirmed?"}
    Merge -->|still open| Wait["Wait for a later reconciliation"]
    Merge -->|merged| Verify["Check approved PR head and target<br/>Verify merge ancestor and tree on target branch"]
    Verify -->|verified| Next["Complete ticket and use verified merge for the next base"]
    Next -->|next reconciliation pass| Inspect
    Inspect -->|ready to admit| Checks["Prerequisites, worker availability,<br/>issue fingerprint, and expected base"]
    Checks -->|guards pass| Manifest["Write ticket-manifest.json<br/>plus goal-project.json and goal-ticket-plan.json"]
    Manifest --> Status["dagu status for stable ticket run ID"]
    Status -->|new run| Enqueue["dagu enqueue interactive-ide.yaml<br/>with the same stable ticket run ID"]
    Status -->|already admitted| Track
    Enqueue --> Root["Independent interactive-ide root run<br/>factory-local queue"]
    Inspect -->|conflicting or stopped| Error["Record blocker for operator review"]
    Checks -->|conflicting state| Error
    Verify -->|conflicting state| Error
    CLI -.-> Dashboard["factory-goals.json<br/>goals, workers, and blockers"]
```

```text
dagu status  --dagu-home <home> --config <config> --run-id <ticket-id> interactive-ide
dagu enqueue --dagu-home <home> --config <config> --run-id <ticket-id> <generated-interactive-ide.yaml>
```

[Scheduled workflow](../workflows/goal-reconcile.yaml) · [Scheduler and Dagu command arguments](../src/Factory.Cli/GoalScheduling.cs)

## 7. Supervised Cline workflow

```mermaid
flowchart TB
    Ticket["Queued ticket uses its manifest"] --> Plan
    Legacy["Standalone issue uses configured issue and plan inputs"] --> Plan
    Plan["plan<br/>factory run plan"] --> PlanGate["Dagu approval on plan<br/>review note and saved digest"]
    PlanGate -->|Retry with feedback| Plan
    PlanGate -->|approve| Prepare["prepare<br/>factory run prepare"]
    Prepare --> Start["start_ticket<br/>factory run start-ticket"]
    Prepare --> Handoff["Isolated Git worktree and handoff<br/>cline-prompt.md for a goal ticket"]
    Start -->|goal ticket| IDE["Reserve one worker and open VS Code"]
    Start -->|standalone issue| Manual["Operator runs factory run start for the run"]
    Manual --> IDE
    IDE --> Work["Operator submits prompt to Cline, supervises,<br/>reviews, commits, and stops Cline"]
    Work --> Outcome["worker_outcome<br/>Dagu human.task"]
    Outcome --> Report["record<br/>factory run report<br/>verify handoff and record clean HEAD on completion"]
    Report --> Validate["review<br/>factory run validate"]
    Validate --> Final["final_approval<br/>Dagu human.task"]
    Final -->|Request changes| Prepare
    Final -->|publication decision| Publish["publish<br/>factory run publish"]
    Publish -->|publish or publish_and_close| Draft["Push reviewed commit, publish draft PR, comment on issue"]
    Publish -->|decline| Reject["Record rejection and stop publication"]
    Handler["Dagu failure or abort handler"] --> Sync["factory run sync"]
```

```mermaid
flowchart LR
    Workflow["factory run prepare"] --> Worktree["Git worktree<br/>codex/factory-{run-id}"]
    Workflow --> Prompt["Prompt includes issue, plan, constraints,<br/>validation, workspace and review feedback"]
    Prompt --> Human["Operator submits prompt in Cline"]
    Worktree --> Cline["Cline edits and runs tools in VS Code"]
    Human --> Cline
    Cline --> Commit["Reviewed local commit"]
    Commit --> Stopped["Operator records outcome and stopped flag"]
    Stopped --> Evidence["Factory verifies current handoff and candidate"]
```

[IDE workflow](../workflows/interactive-ide.yaml) · [Execution and evidence](../src/Factory.Cli/InteractiveWorkflow.cs) · [Prompt and VS Code launcher](../src/Factory.Cli/IdeWorker.cs)

## 8. Validation and publication

```mermaid
flowchart TB
    Candidate["Recorded clean worktree HEAD"] --> Gates["factory run validate"]
    Profile["Saved project validation profile"] --> Gates
    Gates --> Eligible{"Configured gate applies to candidate?"}
    Eligible -->|scaffold absent| Skip["Record skipped gate in evidence"]
    Eligible -->|always applies or scaffold present| Execute["Execute tool with structured arguments<br/>bounded timeout and captured output"]
    Skip --> Report["Gate logs and review status"]
    Execute --> Report
    Report --> Final["Dagu publication form<br/>decision, notes, and manual acceptance"]
    Final -->|correction| Rewind["Rewind to prepare<br/>enforce correction budget and scope"]
    Final -->|publish or publish_and_close| Recheck["Recheck reviewed digest, gates, candidate,<br/>issue state, and closure policy"]
    Recheck --> Title["Push approved SHA to the Factory branch"]
    Title --> Draft["gh pr list, then create or update draft PR"]
    Draft --> Comment["gh issue comment with deduplication marker"]
    Comment --> WorkerDone["Implementation run completed"]
    WorkerDone --> ManualMerge["Human reviews and merges on GitHub"]
    ManualMerge --> GoalDone["Goal reconciler verifies merge and advances the goal"]
    Final -->|decline| Declined["Run rejected"]
```

```mermaid
flowchart LR
    Publish["publish"] --> Ref["Issue reference"]
    Close["publish_and_close"] --> Keyword["Closes issue link<br/>target must be the default branch"]
    Ref --> PR["Draft PR"]
    Keyword --> PR
    PR --> Merge["Human merges the approved PR"]
    Merge --> Confirm["Reconcile merge and configured issue-closure policy"]
```

[Technology profile loader](../src/Factory.Cli/TechnologyProfiles.cs) · [Delivery adapter](../src/Factory.Cli/Delivery.cs)

## 9. Inputs, approvals, and artifacts

```mermaid
flowchart LR
    subgraph Inputs["Dagu values"]
        Params["Typed start parameters"]
        Human["Human-task fields or plan-gate inputs"]
        Output["Saved step outputs"]
        Run["DAG_RUN_ID"]
    end
    Params -->|"FACTORY_PROJECT_* or FACTORY_GOAL_*"| Preview["Preview or goal initialization"]
    Human -->|"decision, notes, selection, stopped, manualAccepted"| Next["Next CLI step"]
    Output -->|"projectPreviewDigest → FACTORY_PROJECT_APPROVED_PREVIEW"| Next
    Output -->|"proposalDigest → FACTORY_DAGU_GOAL_DIGEST"| Next
    Output -->|"planSha256 → FACTORY_DAGU_PLAN_SHA256"| Next
    Output -->|"handoffId → FACTORY_HANDOFF_ID"| Next
    Output -->|"evidenceSha256 → FACTORY_DAGU_EVIDENCE_SHA256"| Next
    Run -->|"bind saved state to this run"| Next
    Next --> Checks["Verify the saved revision before side effects"]
    Preview --> Art["Artifacts directory supplied by Dagu"]
    Checks --> Art
```

| Workflow | Review artifacts |
|---|---|
| Project create, register, configure | `project-preview.md`, `project-change.json`, `project-result.json` |
| Project list | `registered-projects.json` |
| Goal intake | `planning-prompt.md`, `proposal.md`, `proposal.json`, `goal-progress.json` |
| Goal reconciliation | `factory-goals.json` |
| Goal ticket implementation | `ticket-plan.json`, `cline-prompt.md`, `gate-*.log`, `publication-review.md` when ready |

## 10. Persistent state and ownership

```mermaid
flowchart TB
    Local["LOCALAPPDATA/software-factory"] --> Dagu["dagu/<br/>runs, approvals, queues, logs, and artifacts"]
    Local --> State["state/<br/>Factory-owned business state"]
    State --> Projects["projects/{id}.json<br/>registry and technology settings"]
    State --> Goals["goals/{goal-id}/<br/>goal.json, pinned context, proposal revisions,<br/>approval records, issue identifiers"]
    State --> Runs["runs/{dagu-run-id}/<br/>project operation, ticket manifest, run state,<br/>handoff ID, candidate SHA, and quality evidence"]
    State --> Trees["worktrees/{run-id}/<br/>isolated coding workspace"]
    Projects -->|snapshot at goal intake| Goals
    Goals -->|stable ticket run ID and pinned base| Runs
    Runs -->|prepare| Trees
    Runs -->|publish reviewed candidate| Remote["GitHub<br/>canonical issues, branches, PRs, and merges"]
    Remote -->|read back and verify| Goals
```

```mermaid
erDiagram
    REGISTERED_PROJECT ||--o{ DEVELOPMENT_GOAL : "supplies settings snapshot"
    DEVELOPMENT_GOAL ||--o{ PROPOSAL_REVISION : "records versions"
    PROPOSAL_REVISION ||--|{ PROPOSED_TICKET : "contains"
    DEVELOPMENT_GOAL ||--o{ APPROVED_TICKET : "tracks selected work"
    APPROVED_TICKET }o--o{ APPROVED_TICKET : "depends on"
    APPROVED_TICKET ||--o| TICKET_MANIFEST : "backs a root run"
    TICKET_MANIFEST ||--o| WORKFLOW_STATE : "binds execution"
    WORKFLOW_STATE ||--o{ WORKER_OUTCOME : "records handoff attempts"
    WORKFLOW_STATE ||--o| PULL_REQUEST : "publishes reviewed candidate"
```

[State models](../src/Factory.Cli/GoalDomain.cs) · [Run persistence](../src/Factory.Cli/WorkflowState.cs)

## 11. Gateway communication and isolation

```mermaid
sequenceDiagram
    actor Operator
    participant Cline as Cline in VS Code
    participant Gw as ChatGPT Gateway
    participant Ext as Browser extension
    participant Chat as ChatGPT tab

    Operator->>Cline: Start the supervised ticket
    opt Operator configures a separate IDE session
        Operator->>Gw: POST /v1/sessions
        Gw-->>Operator: Session-specific API base
        Operator->>Cline: Set the scoped API base
    end
    Cline->>Gw: POST chat/completions with messages and tools
    Gw->>Gw: Resolve session, check request, enter bounded queue
    Gw->>Ext: Dispatch the request after the model slot is available
    Ext->>Chat: Reuse confirmed chat or open a new one
    Chat-->>Ext: Reply or requested tool call
    Ext-->>Gw: Correlated browser response
    Gw-->>Cline: Text or validated tool call in API format
    opt Cline executes a permitted tool
        Cline->>Cline: Run local or configured MCP tool with Cline controls
        Cline->>Gw: Send the result with its tool-call identity
        Gw->>Ext: Continue the matched browser conversation
    end
```

```mermaid
flowchart TB
    Probe["Factory Gateway readiness<br/>GET capabilities on the selected API base"] --> Mode{"Planning execution"}
    Mode -->|browser transport| Supervised["Operator-driven call through the browser Gateway"]
    Mode -->|verified unattended backend| Native["Optional automated Factory planning"]
    Mode -->|mock| Test["Test fixtures"]
    DaguQueue["Dagu factory-local queue<br/>one concurrent queue slot"] --> Worker["Factory worker reservation<br/>one active coding or validation assignment"]
    ClientA["Scoped IDE client A"] --> Model["Gateway bounded request queue<br/>one active execution slot"]
    ClientB["Scoped IDE client B"] --> Model
    Model --> Monitor["Sanitized diagnostics<br/>health, metrics, and Gateway Monitor"]
```

## 12. Diagnostic and manual entry points

```mermaid
flowchart LR
    Smoke["Start factory-smoke"] --> Doctor["doctor<br/>factory doctor --allow-test-backend"]
    Doctor --> Check["transport<br/>factory gateway check --allow-test-backend"]
    Draft["Start validate-plan with local plan and profile"] --> Validate["validate<br/>factory plan validate"]
    Validate --> Gate["Dagu approval of the saved plan digest"]
    Gate --> Verify["check_revision<br/>factory plan verify-approval"]
    Terminal["Operator diagnostics"] --> Goals["factory goal status"]
    Terminal --> Runs["factory run status"]
    Terminal --> Resources["factory resources check"]
    Terminal --> List["factory project list or project list-details"]
    Terminal --> Readiness["factory gateway check --interactive"]
```

[Smoke workflow](../workflows/factory-smoke.yaml) · [Plan verification workflow](../workflows/validate-plan.yaml)

## 13. Example · Draw a horse with Python

```mermaid
sequenceDiagram
    actor User
    participant Dagu
    participant Factory
    participant GitHub
    participant Cline

    User->>Dagu: Start goal-intake with the Python turtle requirement
    Dagu->>Factory: goal init, goal plan, and goal propose after planner input
    User->>Dagu: Approve the single drawing ticket
    Dagu->>Factory: goal publish
    Factory->>GitHub: Create the approved issue
    Dagu->>Factory: goal reconcile queues interactive-ide
    User->>Dagu: Approve the ticket plan
    Factory->>Cline: Open the assigned VS Code workspace
    User->>Cline: Submit the saved prompt and supervise the edits
    User->>Dagu: Report the stopped worker after committing changes
    Dagu->>Factory: run report and run validate
    User->>Dagu: Confirm the drawing visually and approve publication
    Dagu->>Factory: run publish
    Factory->>GitHub: Publish the draft PR for human review
    User->>GitHub: Review and merge
    Dagu->>Factory: goal reconcile verifies the merge and closes out the goal
```
