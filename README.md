# Personal AI Software Factory

This Windows-first factory uses GitHub for product management, Dagu for orchestration, Cline for coding, and ChatGPT Gateway as the sole model endpoint. The interactive IDE workflow uses native Dagu approvals, a supervised Cline handoff in VS Code, automated validation and an explicitly approved draft PR. See the [Windows workflow runbook](docs/Interactive_IDE_Worker_Operations.md) and the [implementation roadmap](IMPLEMENTATION_ROADMAP.md) for setup and verification.

## Manage projects in Dagu

Use **create-project**, **register-project**, **list-projects**, and **configure-project** from the Dagu dashboard. Review a preview before the Factory creates a repository, imports a checkout, or updates registered settings. Registered projects appear in the goal form without a Dagu restart. [Project management guide](docs/Project_Management_Operations.md)

## Start from a development goal

In Dagu, open **goal-intake**, choose a registered project and enter the goal. Review the proposed tickets before authorizing GitHub issue creation. Dagu queues each ticket in order through the existing supervised Cline workflow. Read the [goal-driven operations guide](docs/Goal_Driven_Factory_Operations.md) for project registration, the horse smoke test, merge verification and recovery.

## Windows setup

Run from this repository with PowerShell 7.6 and .NET SDK 10.0.404. The tool installer pins Dagu 2.27.0 and GitHub CLI 2.106.0, and optionally installs Cline CLI 3.0.76, under `%LOCALAPPDATA%/software-factory/tools`. It uses the release checksums for the Dagu and GitHub CLI archives and the pinned official Cline binary package. It does not create services or change PATH.

```powershell
pwsh -NoProfile -File scripts/Install-Tools.ps1
dotnet build src/Factory.Cli -c Release
pwsh -NoProfile -File scripts/Test-Factory.ps1 -GatewayRoot C:/data/git/chatgpt-gateway
pwsh -NoProfile -File scripts/Test-GatewayReadiness.ps1
pwsh -NoProfile -File scripts/Test-Plan.ps1
pwsh -NoProfile -File scripts/Test-Approval.ps1
pwsh -NoProfile -File scripts/Test-InteractiveFactory.ps1
pwsh -NoProfile -File scripts/Test-GoalFactory.ps1
pwsh -NoProfile -File scripts/Test-ProjectManagement.ps1
```

The Gateway checkout must contain the mock transport and have its Node dependencies installed. The smoke launches a mock Gateway on a temporary loopback port and stops it after the run. Plan tests use synthetic data. The authenticated approval test starts an isolated Dagu server and removes its temporary state after verification.

## Run locally

- `dotnet src/Factory.Cli/bin/Release/net10.0/factory.dll doctor` reports tool versions and Gateway readiness. Set `FACTORY_GATEWAY_URL` to the loopback API base. The default is `http://127.0.0.1:18790/v1`. For an independent client, use the `apiBase` returned by `POST /v1/sessions` with the same loopback host and port. The output reports connectivity, client isolation, transport features and observed availability. `doctor` defaults to the interactive IDE and also reports planning, quality and resource checks. Use `doctor --unattended` for the optional Cline CLI and an authorized programmatic adapter with recent verification. The smoke workflow verifies the mock adapter with an explicit test flag.
- `dotnet src/Factory.Cli/bin/Release/net10.0/factory.dll resources check` samples physical RAM, commit headroom and system-wide commit peak. The measurements are diagnostic. Worker admission is controlled by the host-local worker reservation.
- `pwsh -NoProfile -File scripts/Start-Dagu.ps1` starts Dagu on demand at [127.0.0.1:18791](http://127.0.0.1:18791). On first use, set up the local administrator. The configuration binds IPv4 loopback, requires builtin authentication, and disables the distributed coordinator. Stop it with Ctrl+C. Run state and logs live under `%LOCALAPPDATA%/software-factory/dagu`.
- To review a plan, set `FACTORY_PLAN_PATH` and `FACTORY_PROJECT_PROFILE` to local files outside version-controlled sources before starting Dagu. The [plan](templates/plan.example.json) and [profile](templates/project-profile.example.json) are examples. Use an operator-controlled profile with a verified base commit. Start **validate-plan**, review the plan file, enter a short review note, and approve it. The Factory verifies that the file still matches the revision Dagu presented. This workflow only verifies a local plan. Run `interactive-ide` for the complete supervised handoff and approval workflow.

CLI exit codes are 0 for success, 2 for unknown commands, 20 for blocked or unavailable prerequisites, 21 for cancelled diagnostics, and 22 for invalid plans or approval mismatches. JSON results include a stable status code. Dagu manages the workflow state and approval history.

## Live integration

The default Gateway supports user-driven interactive Cline and Continue without a Gateway key. Use distinct session URLs for independent chats. For unattended workflows, choose an authorized programmatic backend and verify the Cline provider, session state and cancellation against the Gateway. Keep any provider credentials inside the Gateway. See the [unified Gateway revision](docs/Gateway_Architecture_Revision.md). GitHub integration requires an authenticated CLI and an owner-approved disposable repository and Project before exercising issue or PR writes. A human authorizes integration and release.
