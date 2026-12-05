# Software Factory · Factory CLI print reference

Five color-coded Mermaid diagrams for A4 landscape. The first page is the quick reference.

[Detailed Dagu-to-CLI guide](Software_Factory_Architecture_Diagrams.md) · [Architecture print diagrams](Software_Factory_Print_Diagrams.md)

In Dagu, the equivalent prefix is `dotnet "${env.FACTORY_CLI_DLL}"`. Green workflow commands receive their inputs from Dagu.

## 1. Factory CLI at a glance

Start with these read-only checks. Replace the example IDs with the ones shown in your Dagu run or Factory status output.

```powershell
$f = "C:/data/git/softwarefactory/src/Factory.Cli/bin/Release/net10.0/factory.dll"
$ticket = "ticket-716d67b1af9a86465d164b22"
```

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":19,"rankSpacing":20,"padding":11,"wrappingWidth":305},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    subgraph Host["Host readiness"]
        direction TB
        D["dotnet $f doctor --interactive<br/>Tools, VS Code, Gateway, and configured checks"]
        R["dotnet $f resources check<br/>Available RAM, commit headroom, and peak"]
        U["dotnet $f doctor --unattended<br/>Checks optional Cline CLI and unattended readiness"]
        D ~~~ R ~~~ U
    end
    subgraph GW["Gateway capability"]
        direction TB
        G["dotnet $f gateway check --interactive<br/>Can the current IDE path use the Gateway?"]
        A["dotnet $f gateway check --unattended<br/>Is the backend verified for unattended use?"]
        T["dotnet $f gateway check<br/>--allow-test-backend<br/>Simulator fixture readiness"]
        G ~~~ A ~~~ T
    end
    subgraph State["Saved Factory state"]
        direction TB
        O["dotnet $f goal status horse-goal-smoke<br/>Goal stage, issues, tickets, and blockers"]
        I["dotnet $f run status $ticket<br/>Worker stage, handoff, checks, and PR"]
        P["dotnet $f project list-details<br/>Registered projects, tools, and validation"]
        O ~~~ I ~~~ P
    end
    Host ~~~ GW ~~~ State
    classDef read fill:#E5F0FB,stroke:#47759D,stroke-width:1.4px,color:#132439
    classDef dagu fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.4px,color:#132439
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.4px,color:#132439
    classDef manual fill:#F1E9F9,stroke:#76519E,stroke-width:1.4px,color:#132439
    class D,R,U,G,A,T,O,I,P read
```

- **All goals or runs.** Use `dotnet $f goal status` or `dotnet $f run status` without an ID for the corresponding dashboard or list.
- **Default modes.** `dotnet $f doctor` defaults to interactive. `dotnet $f gateway check` defaults to unattended.
- **Fixture readiness.** `dotnet $f doctor --allow-test-backend` checks the configured simulator. The smoke workflow uses both test-mode commands.

## 2. Project registry commands

Dagu supplies project form inputs and the approved preview. Terminal commands can inspect the registry or register from a trusted file.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":19,"rankSpacing":20,"padding":11,"wrappingWidth":305},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    subgraph Browse["Read the registry"]
        direction TB
        A["dotnet $f project list<br/>Project IDs, repos, and base branches"]
        B["dotnet $f project list-details<br/>Technology, checkout, tools, and gate status"]
        A ~~~ B
    end
    subgraph Changes["Dagu project workflow"]
        direction TB
        C["dotnet $f project preview<br/>Example: configure smoke-test"]
        D["Approve project-preview.md<br/>or cancel the change"]
        E["dotnet $f project apply<br/>Create, import, register, or update"]
        C --> D --> E
    end
    subgraph Admin["Setup and maintenance"]
        direction TB
        F["dotnet $f project register<br/>C:/factory-config/puzzle.json"]
        G["dotnet $f project refresh<br/>Regenerate the Dagu project selectors"]
        F ~~~ G
    end
    Browse ~~~ Changes ~~~ Admin
    classDef read fill:#E5F0FB,stroke:#47759D,stroke-width:1.4px,color:#132439
    classDef dagu fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.4px,color:#132439
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.4px,color:#132439
    classDef manual fill:#F1E9F9,stroke:#76519E,stroke-width:1.4px,color:#132439
    class A,B read
    class C,E,G dagu
    class D human
    class F manual
```

- **Example form.** In configure-project, select smoke-test and enter Smoke test sandbox as the display name. Review the preview in Artifacts.
- **Trusted file registration.** The puzzle.json example must contain a valid project definition with an unused ID. The command adds the entry and rejects duplicate IDs.
- **Selector refresh.** The launcher supplies the source and generated-workflow directories. Reopen the Dagu Start form after a successful refresh.

## 3. Goal commands

Dagu passes the run ID, form values, and proposal outputs. The scheduled reconciler advances approved work across ticket runs.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":19,"rankSpacing":17,"padding":11,"wrappingWidth":305},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    subgraph Intake["1. Start goal-intake"]
        direction TB
        A["dotnet $f goal init<br/>Pin the registered project and base revision"]
        B["dotnet $f goal plan<br/>Prepare the planning prompt or generated draft"]
        C["dotnet $f goal propose<br/>Validate planner JSON and save the proposal"]
        A --> B --> C
    end
    subgraph Approval["2. Review in Dagu"]
        direction TB
        D["Approve or reject<br/>Example: select the draw-horse ticket"]
        E["dotnet $f goal publish<br/>Create selected issues or record rejection"]
        F["dotnet $f goal sync<br/>Failure or abort handler"]
        D --> E
        E ~~~ F
    end
    subgraph Progress["3. Track and advance"]
        direction TB
        G["dotnet $f goal reconcile<br/>Scheduled every minute to queue or verify tickets"]
        H["dotnet $f goal status horse-goal-smoke<br/>Read the goal, linked tickets, and blockers"]
        G ~~~ H
    end
    Intake --> Approval --> Progress
    classDef read fill:#E5F0FB,stroke:#47759D,stroke-width:1.4px,color:#132439
    classDef dagu fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.4px,color:#132439
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.4px,color:#132439
    classDef manual fill:#F1E9F9,stroke:#76519E,stroke-width:1.4px,color:#132439
    class A,B,C,E,F,G dagu
    class D human
    class H read
```

- **Concrete input.** The saved horse-goal-smoke run uses smoke-test and asks for a Python turtle drawing. Its approved proposal selects draw-horse.
- **Request changes.** Dagu rewinds to goal plan with feedback. The revised draft goes through goal propose and a fresh review.
- **Reconciliation has effects.** The scheduled command scans approved goals. It can enqueue ticket runs and verify merged PRs before advancing.

## 4. Implementation commands

A managed ticket enters interactive-ide with a saved manifest. Dagu provides the handoff ID and binds the approved evidence to publication.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":19,"rankSpacing":17,"padding":11,"wrappingWidth":305},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    subgraph Prepare["1. Prepare the worker"]
        direction TB
        A["dotnet $f run plan<br/>Read the issue and save a pinned plan"]
        B["dotnet $f run prepare<br/>After approval, create the worktree and prompt"]
        C["dotnet $f run start-ticket<br/>Reserve and start the managed ticket worker"]
        A -->|plan approval| B --> C
    end
    subgraph Check["2. Implement and check"]
        direction TB
        D["Supervise Cline, review edits, commit,<br/>and confirm the worker stopped"]
        E["dotnet $f run report<br/>Record the outcome and clean HEAD on completion"]
        F["dotnet $f run validate<br/>Run configured checks and record evidence"]
        D --> E --> F
    end
    subgraph Ship["3. Publish or recover"]
        direction TB
        G["Review checks and decide<br/>publish, publish_and_close, or decline"]
        H["dotnet $f run publish<br/>Apply the decision to the reviewed candidate"]
        J["dotnet $f run sync<br/>Failure or abort handler"]
        G --> H
        H ~~~ J
    end
    Prepare --> Check --> Ship
    classDef read fill:#E5F0FB,stroke:#47759D,stroke-width:1.4px,color:#132439
    classDef dagu fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.4px,color:#132439
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.4px,color:#132439
    classDef manual fill:#F1E9F9,stroke:#76519E,stroke-width:1.4px,color:#132439
    class A,B,C,E,F,H,J dagu
    class D,G human
```

- **Standalone issue example.** `dotnet $f run start standalone-123` starts a prepared standalone run. Replace this illustrative ID with the ID Dagu shows.
- **Managed ticket example.** `dotnet $f run status $ticket` shows the saved handoff, validation, and PR state. The workflow calls run start-ticket for managed tickets.
- **Correct and retry.** Use Request changes at final review to rerun preparation. For a failed approved step, retry on the same run and inspect its artifacts.

## 5. Verify a plan and read the result

Use a real plan and its matching project profile. The local validation command can read the files before the separate Dagu approval check.

```powershell
$env:FACTORY_PLAN_PATH = "C:/factory-config/plan.json"
$env:FACTORY_PROJECT_PROFILE = "C:/factory-config/project.json"
```

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":25,"rankSpacing":35,"padding":11,"wrappingWidth":305},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart TB
    subgraph V["validate-plan workflow"]
        direction LR
        A["dotnet $f plan validate<br/>Check the plan and calculate its SHA-256"]
        B["Review and approve the exact revision in Dagu"]
        C["dotnet $f plan verify-approval<br/>Dagu supplies the approved SHA and review note"]
        A --> B --> C
    end
    subgraph Codes["Exit codes used by the CLI"]
        direction LR
        D["0<br/>Success"]
        E["2<br/>Unknown command"]
        F["20<br/>Readiness or local-state failure"]
        G["21<br/>Timed out or cancelled"]
        H["22<br/>Plan or workflow guard failed"]
        D ~~~ E ~~~ F ~~~ G ~~~ H
    end
    V ~~~ Codes
    classDef read fill:#E5F0FB,stroke:#47759D,stroke-width:1.4px,color:#132439
    classDef dagu fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.4px,color:#132439
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.4px,color:#132439
    classDef manual fill:#F1E9F9,stroke:#76519E,stroke-width:1.4px,color:#132439
    class A,D,E,F,G,H read
    class B human
    class C dagu
```

- **Run locally.** Set the two paths above to existing files and use `dotnet $f plan validate` for a local check. Its output includes the digest.
- **Verify after review.** Set the same paths in the shell that launches Dagu. Start validate-plan. Dagu calls plan verify-approval after you approve.
- **Read the details.** On a nonzero result, inspect the JSON code and message. For a workflow step, open its Dagu logs or artifacts.
