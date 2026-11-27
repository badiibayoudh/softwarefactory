
# Interactive Cline workflow on Windows

The Factory uses Dagu for decisions and workflow state, Cline inside VS Code for supervised work, and the loopback Gateway for model communication. The [assessment and architecture](Interactive_IDE_Worker_Phase_A.md) explains the decisions. The implementation uses a manual Cline task handoff through the existing extension. It does not depend on a companion extension or a Cline CLI process.

For new development goals, use the [goal-driven workflow](Goal_Driven_Factory_Operations.md). This guide covers the existing entry point for a GitHub issue and the underlying Cline worker.

## Install and prepare

From the Factory checkout, install the pinned Dagu and GitHub CLI tools and build the CLI.

~~~powershell
pwsh -NoProfile -File scripts/Install-Tools.ps1
dotnet build src/Factory.Cli -c Release
~~~

Install VS Code and Cline through their normal installers. Use a VS Code desktop profile where Cline is enabled and where your existing Godot, Mobile and Context7 MCP settings are available. Configure Cline's OpenAI-compatible provider with the Gateway API base and model in the project profile. The normal API base is http://127.0.0.1:18790/v1 and the usual browser model is `auto`. Use `unused` if the provider UI requires a key. The Gateway remains loopback-only. Use a GitHub CLI login with access to the explicitly selected project and repository.

Copy [the interactive project profile](../templates/interactive-project.example.json) and [the plan example](../templates/plan.example.json) to a private directory outside tracked sources. Replace the repository, exact base commit, branch, matching validation class, contents and acceptance criteria. The source checkout's fetch and push `origin` must identify the same approved GitHub repository. Use the profile as trusted operator configuration. Gate IDs must be unique. Allowed tools are `dotnet`, `node`, `git`, `python` and `pwsh`. Each gate takes a command argument array and bounded timeout. Configure only commands you want to run on the local machine.

Set these environment variables in the shell that starts Dagu.

~~~powershell
$env:FACTORY_REPOSITORY_PATH = 'C:\data\git\your-project'
$env:FACTORY_PROJECT_PROFILE = 'C:\factory-config\project.json'
$env:FACTORY_ISSUE_NUMBER = '123'
$env:FACTORY_PLAN_PATH = 'C:\factory-config\plan.json'
$env:FACTORY_GATEWAY_URL = 'http://127.0.0.1:18790/v1'
$factory = Join-Path $PWD 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
dotnet $factory doctor
pwsh -NoProfile -File scripts/Start-Dagu.ps1
~~~

`doctor` reports IDE discovery, model capabilities, planning and validation readiness, and memory headroom. A discovered extension does not verify its provider. `FACTORY_VSCODE_EXE` can supply an absolute path to `Code.exe`. The pinned headless CLI is optional. Install it with `-IncludeHeadlessCline` only to use the separate `doctor --unattended` compatibility check. This workflow does not start headless Cline.

Choose `"planningMode": "manual"` to use `FACTORY_PLAN_PATH`. Use `"planningMode": "gateway"` only with a configured Gateway backend that is already verified and authorized for unattended planning. Browser HTTP connectivity alone never satisfies that condition. The workflow saves the issue, the exact plan revision and its SHA-256. Any Factory-managed model call goes through the Gateway.

## Run and supervise a task

1. Open [Dagu on localhost](http://127.0.0.1:18791), sign in to its local UI, then start `interactive-ide`. Open the saved plan listed in the step output. Enter a short review note and select **Approve** to approve that revision. Use **Reject** to stop. To request changes, select **Retry**, enter a review note and include your feedback. For a manual plan, save the revised input file first.
2. After approval, Dagu prepares a Factory-owned worktree and a Markdown prompt. The worker outcome form shows the run ID, prompt path and workspace. In another PowerShell window, from the Factory checkout, run `dotnet $factory run start <run-id>`. This checks readiness and reserves the single worker slot. It opens the worktree if auto-open is enabled. With auto-open disabled, open the supplied workspace yourself.
3. Check the Cline provider against the prompt, open a new Cline task, and submit the prompt. Review edits and approve tool calls and commands in Cline. Review the result, commit the intended changes on the assigned branch, and stop the task. In Dagu submit **completed** and confirm that Cline stopped. The Factory captures the commit from the clean assigned worktree. You can also report **failed**, **cancelled**, **changes_requested** or **blocked**. Give a reason in the notes. Only a completed outcome runs project checks.
4. Inspect the checks and proposed PR file at final review. For failed checks or requested changes, use **Request changes** and enter your feedback. The default permits one correction attempt and generates a new prompt in the same worktree. If the approved scope needs to change, start a new run with fresh plan approval. Do the same when the correction limit is reached.
5. For passing checks, review the exact candidate and acceptance evidence. Open the saved `reviewPath` from the step output and enter your review notes. The Factory compares its saved digest, quality evidence and candidate before publishing. Select **publish_and_close** when the reviewed commit fully resolves the issue and the PR targets the repository’s default branch. The Factory adds a GitHub closing link. GitHub closes the issue after a human merges the PR. Select **publish** for a reference-only PR, or **decline** to stop. Both publication choices authorize a branch push, draft PR and issue comment. GitHub Projects can move a closed issue to Done using its configured closure workflow. Use an approved disposable project and issue for live acceptance.

## Status and recovery

- `dotnet $factory run status` lists runs. Add a run ID to see its stage, handoff, commit, gates and evidence. The state lives in `%LOCALAPPDATA%\software-factory\state` and the Dagu run is the approval history. Check Dagu for terminal decisions made while a run was waiting. Dagu 2.27.0 can persist a rejection directly without launching another Factory command. Keep both records for active runs. Prompt and check artifacts can contain project material. Share them selectively.
- `resources check` reports physical memory and commit headroom for diagnostics. The Factory does not apply a minimum memory threshold. The slot policy covers Factory-managed workers. Stop independently started Cline runs before starting a Factory worker.
- If the IDE closed or Dagu was stopped while the worker remained active, use the recorded handoff to reopen the same workspace and prompt manually. Stop Cline before reporting the outcome. The Factory will retain the slot across process restarts until it receives that confirmation. If a Dagu run was aborted, record a stopped outcome from PowerShell with `FACTORY_HANDOFF_ID`, `FACTORY_WORKER_OUTCOME=cancelled` and `FACTORY_WORKER_STOPPED=true`, then `dotnet $factory run report <run-id>`.
- If an approved Dagu step failed to resume, use the UI's resume or retry action on the same run. Check the recorded Factory state first. If a submitted outcome contains a bad digest or commit, correct the input before retrying the affected step, or record a stopped outcome and start a fresh approved run. Plans, candidates and evidence must match the approval. Runs started with an earlier workflow definition still display its original approval form. If worktree files or local Git refs diverge, reconcile them explicitly.
- If a publication attempt failed, use the same approved run and inspect the remote branch and PR first. The Factory checks the remote head and uses the existing PR identity on retry. A divergent branch or conflicting PR requires operator reconciliation. Keep PR and issue changes under the publishing approval.
- Git worktrees are retained for review and troubleshooting. When the run is terminal and you have recovered any work you need, remove the worktree with Git after checking it is clean. Removing a worktree does not remove a GitHub PR.

## Verification

Run the Factory regression scripts from the repository root after building.

~~~powershell
pwsh -NoProfile -File scripts/Test-GatewayReadiness.ps1
pwsh -NoProfile -File scripts/Test-Factory.ps1 -GatewayRoot C:/data/git/chatgpt-gateway
pwsh -NoProfile -File scripts/Test-Plan.ps1
pwsh -NoProfile -File scripts/Test-Approval.ps1
pwsh -NoProfile -File scripts/Test-InteractiveFactory.ps1
~~~

The interactive regression uses mock issue, Gateway and PR interactions, temporary Git repositories and the real pinned Dagu runtime. It exercises independent CLI invocations, an approval revision, workspace isolation, worker outcomes, a failed gate, correction, final approval, and duplicate protection. For live acceptance, follow the same workflow against an approved disposable repository and a permitted model path. Confirm the assigned workspace opens in VS Code, a Cline request goes through Gateway, an existing MCP tool is available, Dagu resumes after the stopped outcome, and publication waits for explicit approval.
