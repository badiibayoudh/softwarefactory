
# Goal-driven Software Factory operations

Open [Dagu](http://127.0.0.1:18791/dags) and choose **goal-intake → Start**. Select a registered project, give the goal a title and description, and add constraints, acceptance criteria or a priority as needed. The Factory fetches the project's configured target branch, records the current commit and checks the checkout and GitHub access. It reads registered documentation from that commit. A dirty checkout is recorded and preserved. Implementation runs in a separate worktree.

## Start with an existing issue

Select the registered project and an open **existingIssue** in the **goal-intake** start form. Run **list-projects** and reopen the form to refresh the list. If the issue is outside the list, leave **existingIssue** at **new-goal** and enter its number or GitHub URL in **issueReference**. The title and description are optional for existing issues. With the default **project** planning option, Dagu prepares a one-ticket proposal from the issue and goes directly to **proposal_approval**. Review **proposal.md** and approve it to queue work on the original issue. Select **Request changes** to add scope instructions to a revised proposal. Choose **interactive** or **gateway** if you want a planner to refine the ticket first.

## Plan and approve

1. Open **Actions → planner_input**. For the browser Gateway, download **planning-prompt.md** from the run's **Artifacts** and give it to your supervised planner through the configured Gateway client. Paste its JSON response into **Structured planner response**. Automated planning requires a verified unattended Gateway transport. If it generates a proposal, use **generated_planner_input** to continue with it or paste a replacement.
2. Open **proposal.md** in **Artifacts** to review the approach, ticket order, criteria, dependencies and quality gates. In **proposal_approval**, choose **approve** or **reject**, enter a review note and select **Complete task**. Leave the selection blank to approve the whole proposal, or enter comma-separated ticket keys with every prerequisite. Choose **Request changes** and explain the changes to edit priorities, adjust criteria, split or combine tickets, or remove work. The revision goes through a fresh review.
3. After approval, the Factory creates the selected GitHub issues for a new goal or links the existing issue you selected. Each issue records the goal, proposal revision, criteria and links to its prerequisites. The next reconciliation pass queues the first eligible ticket. Use the newest **goal-reconcile** run and its **factory-goals.json** artifact to find issue links and ticket run IDs.

## Implement and review a ticket

1. Open the ticket's **interactive-ide** run in Dagu and review the generated plan. Approve that ticket plan with a review note.
2. The Factory registers the reservation and opens the assigned worktree in VS Code. Download **cline-prompt.md** in the Dagu run and paste it into Cline. Keep Cline configured to use the Gateway and supervise its work in VS Code. A prompt submission still takes one manual action. If the automatically opened workspace is unavailable on the desktop, open the workspace path shown in the worker task.
3. Review and commit the changes in the assigned worktree. Stop Cline and submit the outcome in **worker_outcome**. The Factory captures the clean Git HEAD for completed work.
4. Read the checks and **publication-review.md** in **Artifacts**. If a gate fails or the changes need correction, choose **Request changes** and enter focused feedback. The Factory generates a new prompt for the same isolated worktree and uses the registered correction limit. A material scope change requires a new approved goal.
5. Run any manual acceptance checks and confirm them in the publication form. Choose **publish_and_close** when the issue should close on merge or **publish** when the project permits a reference-only PR. Both choices require review notes and authorize publishing a draft PR. **Decline** records the decision.
6. Review the draft PR on GitHub and merge it yourself. When the approved head and target branch are confirmed, the Factory verifies the merge is on the target and includes the reviewed tree. Projects configured to require closure also wait for the issue to close. Reconciliation then queues the next ticket from the verified, newly fetched base.

## Horse smoke test

The registered project is **smoke-test**. Use **Draw a horse with Python** as the title and request a standard-library turtle script named `draw_horse.py`. Running `python draw_horse.py` should open a window with a recognizable horse. Request brief usage instructions and keep existing smoke-test files intact. One ticket is sufficient. Check the **python-syntax** and **git-diff-check** results before visually verifying the drawing.

The initial live run is [horse-goal-smoke](http://127.0.0.1:18791/dags/goal-intake?remoteNode=local&run=horse-goal-smoke). It reached **planner_input** after fetching the real smoke repository's `main`. The live run is still pending supervised planning and approval.

## Register another project

Use **create-project** or **register-project** in Dagu for normal registration. The Factory refreshes the registry selectors as part of the approved operation. See the [project management guide](Project_Management_Operations.md) for field descriptions, previews and recovery.

### CLI setup for fixtures and local automation

Create a project description using `config/projects/smoke-test.json` as an example. Register it once and start Dagu with the project definitions generated from the registry.

```powershell
dotnet build src/Factory.Cli -c Release
dotnet src/Factory.Cli/bin/Release/net10.0/factory.dll project register C:/path/to/project.json
pwsh -NoProfile -File scripts/Start-Dagu.ps1
```

The registry accepts a trusted checkout and GitHub identity, target branch, fixed validation commands, permitted resource classes, optional documentation, coding standards, MCP requirements and issue labels. Set `requireIssueClosure` for projects whose approved PRs must close issues on their default branch. The optional `minimumAvailablePhysicalMiB` setting defers worker start and validation when the Windows available-physical-memory sample is below that value. Leaving it unset keeps memory diagnostic only. Registered commands can execute locally and should be administered from a trusted checkout. Generated Dagu definitions under the Dagu home are refreshed from the repository and registry when the launcher starts.

## Workflow state ownership

Dagu stores runtime attempts, pending actions and their operator decisions. The Factory stores the approved goal revision, ticket order, issue and PR links, Git bases and worker assignment. GitHub supplies the issue and merge status. The Factory completes a ticket only after the configured merge and closure checks pass.

```mermaid
flowchart LR
    Intake[Dagu goal intake] --> Planning[Planning and proposal review]
    Planning -->|Request changes| Planning
    Planning -->|Reject| Cancelled[Goal cancelled]
    Planning -->|Approve| Issues[Create selected GitHub issues]
    Issues --> Queue[Dagu ticket queue]
    Queue --> Worker[Supervised Cline worker]
    Worker --> Gates[Quality gates and publication review]
    Gates -->|Request changes| Worker
    Gates -->|Approve| PR[Publish draft pull request]
    PR --> Merge[Verify human merge]
    Merge -->|Eligible ticket remains| Queue
    Merge -->|All tickets complete| Complete[Goal completed]
```

## Recovery

| Situation | Action |
| --- | --- |
| Dagu restarted while waiting | Reopen the same run. The action, saved manifest and worker reservation persist. After an abrupt stop, allow time for Dagu's previous scheduler lease to expire before expecting queued steps to run. |
| Browser Gateway unavailable for automated planning | Open `planning-prompt.md` and use the supervised planning task when your Gateway client is available. A validated proposal can continue through approval and issue creation without a live model. |
| Issue creation lost its response | Retry the failed Dagu publication step with the original approval. The Factory searches GitHub for the durable goal/ticket marker before reconciling a write with an uncertain outcome. If no matching issue is discoverable, inspect the repository before creating a new approved goal. |
| Target branch advanced or issue was edited | Inspect the blocker in the goal artifact or ticket log. Approve remaining work against the new base or scope in a new goal. |
| VS Code closed during implementation | Reopen the worktree from the current assignment. The Factory keeps the worker reservation until a stopped outcome is recorded. |
| Worker already active or optional memory floor is unmet | Keep the existing worker active until it is stopped and reported. For a configured memory floor, free enough memory and retry the blocked native Dagu step. |
| Draft PR is ready | Complete or decline publication from Dagu. Merge in GitHub after review and inspect the next reconciliation result. |

## Local verification

Build the Release CLI, then run `scripts/Test-GoalFactory.ps1` for the goal fixtures. It starts a separate loopback Dagu server, uses a temporary Git checkout and simulated GitHub writes, and verifies native actions and persisted run data. Run `scripts/Test-InteractiveFactory.ps1` to verify the issue-driven path and the bounded correction workflow. Both scripts use the pinned Dagu release.
