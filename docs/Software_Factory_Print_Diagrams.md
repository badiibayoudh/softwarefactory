# Software Factory · Print diagrams

Four color-coded pages for A4 landscape. Start with the architecture map, then use the detail views as needed.

[Detailed Dagu-to-CLI guide](Software_Factory_Architecture_Diagrams.md)

## 1. Software Factory

Dagu coordinates the work. The Factory verifies and applies decisions. Cline works in VS Code, and a person approves and merges.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":48,"rankSpacing":34,"wrappingWidth":248,"padding":13},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"17px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF"}}}%%
flowchart TB
    H["Operator<br/>Sets goals and decides what ships"]
    D["Dagu :18791<br/>Forms, approvals, scheduling"]
    C["VS Code + Cline<br/>Implements in an isolated worktree"]
    F["Factory CLI<br/>Verifies and applies approved operations"]
    M["ChatGPT Gateway :18790<br/>Queues and routes model requests"]
    S[("Factory state<br/>Registry, plans, and evidence")]
    G["GitHub<br/>Issues and pull requests"]
    B["ChatGPT browser<br/>Interactive model session"]
    H -->|start and approve| D
    H -->|supervise| C
    D -->|run commands| F
    C -->|model requests| M
    F --> S
    F -->|publish draft PR| G
    M <-->|extension| B
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.5px,color:#132439
    classDef control fill:#E4EFFB,stroke:#3E6996,stroke-width:1.5px,color:#132439
    classDef factory fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.5px,color:#132439
    classDef model fill:#F1E9F9,stroke:#76519E,stroke-width:1.5px,color:#132439
    classDef git fill:#E9EEF4,stroke:#586D84,stroke-width:1.5px,color:#132439
    class H human
    class D control
    class F,S factory
    class C,M,B model
    class G git
```

- **Where to start.** Use the Dagu dashboard to register projects, submit goals, and check approvals.
- **Where work lives.** The Factory prepares the isolated worktree. Cline edits it. GitHub holds issues and merged changes.
- **Who makes the call.** You approve scope and publication in Dagu, then review and merge the PR on GitHub.

## 2. From goal to verified merge

A goal can produce several tickets. Each ticket runs separately and later tickets wait for verified predecessor merges.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":15,"rankSpacing":27},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    subgraph P["1. Define the goal"]
        direction TB
        A["Register project<br/>Repository and validation profile"]
        B["Submit goal in Dagu<br/>Requirements and acceptance criteria"]
        C["Approve reviewed proposal"]
        I["Factory creates the selected issues"]
        A --> B --> C --> I
    end
    subgraph W["2. Implement a ticket"]
        direction TB
        J["Reconciler queues interactive-ide"]
        K["Approve pinned ticket plan"]
        L["Supervise Cline in VS Code<br/>Commit changes and stop the worker"]
        M["Factory records the candidate<br/>and runs quality checks"]
        J --> K --> L --> M
    end
    subgraph R["3. Deliver the change"]
        direction TB
        N["Approve publication"]
        O["Factory pushes reviewed commit<br/>and publishes a draft PR"]
        Q["Review and merge on GitHub"]
        V["Reconciler verifies the merge"]
        N --> O --> Q --> V
    end
    P --> W --> R
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.5px,color:#132439
    classDef control fill:#E4EFFB,stroke:#3E6996,stroke-width:1.5px,color:#132439
    classDef factory fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.5px,color:#132439
    classDef model fill:#F1E9F9,stroke:#76519E,stroke-width:1.5px,color:#132439
    classDef git fill:#E9EEF4,stroke:#586D84,stroke-width:1.5px,color:#132439
    class A,I,M,O,V factory
    class B,J control
    class C,K,N,Q human
    class L model
```

- **Goal intake completion.** The intake run can succeed as soon as the approved issues are created.
- **Ticket run completion.** The implementation run can succeed when it publishes the draft PR.
- **Factory goal completion.** All approved tickets need verified merges and any required issue closure.

## 3. What approvals unlock

Dagu stores the decision. The CLI checks it against saved state, then applies the specific change you approved.

```mermaid
%%{init: {"theme":"base","flowchart":{"htmlLabels":false,"curve":"linear","nodeSpacing":24,"rankSpacing":67},"themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"16px","lineColor":"#52677D","edgeLabelBackground":"#FFFFFF","clusterBkg":"#F7F9FC","clusterBorder":"#CBD6E2"}}}%%
flowchart LR
    A["Approve project preview"] --> B["factory project apply"] --> C["Create a repo, import a checkout,<br/>or save configuration"]
    D["Approve goal proposal"] --> E["factory goal publish"] --> F["Create selected GitHub issues"]
    G["Approve ticket plan"] --> H["factory run prepare"] --> I["Prepare worktree and Cline handoff"]
    J["Approve publication evidence"] --> K["factory run publish"] --> L["Push reviewed commit<br/>and publish draft PR"]
    classDef human fill:#FBE8CB,stroke:#A45C19,stroke-width:1.5px,color:#132439
    classDef control fill:#E4EFFB,stroke:#3E6996,stroke-width:1.5px,color:#132439
    classDef factory fill:#E1F2E8,stroke:#3F7E61,stroke-width:1.5px,color:#132439
    classDef model fill:#F1E9F9,stroke:#76519E,stroke-width:1.5px,color:#132439
    classDef git fill:#E9EEF4,stroke:#586D84,stroke-width:1.5px,color:#132439
    class A,D,G,J human
    class B,C,E,H,I,K factory
    class F,L git
```

- **Trace a decision.** Open Actions and Artifacts in the Dagu run. A saved digest binds approval to the reviewed version.
- **Resume an interrupted run.** Retry the same step and run ID. The Factory checks the existing intent and result before continuing.
- **Handle changes.** Request changes to revise a proposal or correct a candidate. A moved base or edited issue can block progress.

## 4. How Cline reaches ChatGPT

Cline requests model responses through the local Gateway. A tool call returns to Cline for execution under its own controls.

```mermaid
%%{init: {"theme":"base","themeVariables":{"fontFamily":"Segoe UI, Arial, sans-serif","fontSize":"15px","actorBkg":"#F1E9F9","actorBorder":"#76519E","actorTextColor":"#132439","actorLineColor":"#B3C0CF","signalColor":"#52677D","signalTextColor":"#132439","labelBoxBkgColor":"#F9FBFD","labelBoxBorderColor":"#C7D2DE","labelTextColor":"#132439","loopTextColor":"#132439","noteBkgColor":"#F4EBFA","noteBorderColor":"#9A7CB9","noteTextColor":"#132439"},"sequence":{"showSequenceNumbers":false,"actorMargin":41,"width":156,"height":34,"messageMargin":19,"messageFontSize":16,"noteFontSize":15,"noteMargin":8,"actorFontSize":16,"diagramMarginX":13,"diagramMarginY":8,"mirrorActors":false,"useMaxWidth":false}}}%%
sequenceDiagram
    box rgb(248,244,252) IDE and model transport
        participant C as Cline in VS Code
        participant G as Gateway :18790
        participant B as Browser extension
    end
    box rgb(244,247,251) Model session
        participant M as ChatGPT tab
    end
    C->>G: Send messages and tool definitions
    Note over G: Match session and wait for model slot
    G->>B: Dispatch the request
    B->>M: Submit to the matched conversation
    M-->>B: Reply or requested tool call
    B-->>G: Return the correlated reply
    G-->>C: Deliver text or a validated tool call
    opt Cline executes a permitted tool
        C->>C: Run a local tool or invoke MCP
        C->>G: Send the result with its tool-call ID
    end
```

- **Separate client sessions.** A scoped API URL helps keep conversation and tool state separate across IDE clients.
- **Different limits.** The Factory reserves one active coding or validation assignment. The Gateway has one active model slot.
- **Browser transport.** Planning and coding through the signed-in browser are supervised. Automated planning needs verified unattended support.
