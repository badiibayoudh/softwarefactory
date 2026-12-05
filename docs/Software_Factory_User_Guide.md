# Software Factory User Guide

Start in Dagu. Use Cline in VS Code to implement each ticket, then review and merge the approved change on GitHub.

```mermaid
flowchart LR
    G["Submit goal"] --> P["Approve tickets"]
    P --> C["Supervise Cline"]
    C --> V["Review checks"]
    V --> D["Approve draft PR"]
    D --> M["Merge on GitHub"]
    classDef dagu fill:#dbeafe,stroke:#2563eb,color:#172554
    classDef cline fill:#ede9fe,stroke:#7c3aed,color:#2e1065
    classDef github fill:#dcfce7,stroke:#15803d,color:#052e16
    class G,P,V,D dagu
    class C cline
    class M github
```

## Start your session

1. Start the Gateway with `npm start` from its checkout. Keep the browser extension connected to a signed-in ChatGPT tab. In Cline, the usual OpenAI-compatible base URL is `http://127.0.0.1:18790/v1` and the model is `auto`.
2. From the Factory checkout, run `pwsh -NoProfile -File scripts/Start-Dagu.ps1` if Dagu is stopped. Sign in to the [Dagu dashboard](http://127.0.0.1:18791/dags).
3. Use **list-projects → Start → Artifacts** to find your registered project. For an existing repository, run **register-project**, check **project-preview.md**, then approve the change. [Project setup](Project_Management_Operations.md)

## Submit and approve a goal

1. Open **goal-intake → Start** and select the project. To work an existing ticket, select **existingIssue** and keep the default **project** planning option. Dagu prepares the proposal and opens **proposal_approval**.
2. For a new goal, enter its title, description, constraints and acceptance criteria. In **Actions → planner_input**, submit **planning-prompt.md** through your supervised Gateway client and paste the returned JSON into **Structured planner response**. If the Factory generated a proposal, use **generated_planner_input** to continue.
3. Read **proposal.md**. In **proposal_approval**, choose **approve**, add a note and select **Complete task**. A blank ticket selection approves all proposed tickets. The Factory creates the issues and queues eligible tickets.

**Example goal** — In `smoke-test`, request `draw_horse.py` using Python's standard-library `turtle`. Accept it when `python draw_horse.py` opens a window showing a recognizable horse. Keep existing files intact.

## Implement, verify and publish

1. Open the ticket's **interactive-ide** run. Review its plan, enter a note and select **Approve**. In the assigned VS Code worktree, start a Cline task with **cline-prompt.md** from **Artifacts**.
2. Review and commit the changes in that worktree. Stop Cline. In **worker_outcome**, choose **completed**, confirm Cline has stopped and select **Complete task**. The Factory captures the commit from the clean worktree and runs the checks.
3. Read **publication-review.md** and perform any listed manual checks. In **final_approval**, add review notes and choose **publish_and_close** if the change fully resolves the issue and targets the default branch, or **publish** for a reference-only PR where allowed. Select **Complete task** to authorize the draft PR. Use **Request changes** if the candidate needs corrections.
4. In GitHub, review the draft PR, mark it ready for review and merge it yourself. The Factory verifies the merge and any required issue closure, then queues the next eligible ticket.

## Find progress

**Actions** shows pending decisions. **Artifacts** holds prompts and reports. The latest **goal-reconcile** run's **factory-goals.json** lists ticket progress and run IDs. If a step fails, check its **Log** before retrying the same run.

[Setup and recovery](Interactive_IDE_Worker_Operations.md) · [Architecture diagrams](Software_Factory_Architecture_Diagrams.md) · [CLI command reference](Software_Factory_CLI_Command_Reference.md)
