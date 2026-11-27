# Personal AI Software Factory

This Windows-first factory uses GitHub for product management, Dagu for orchestration, Cline for coding, and ChatGPT Gateway as the sole model endpoint. The current implementation covers the local foundation and the plan approval gate. See the [implementation roadmap](IMPLEMENTATION_ROADMAP.md) for the live integration gates and test evidence.

## Windows setup

Run from this repository with PowerShell 7.6 and .NET SDK 10.0.404. The tool installer pins Dagu 2.27.0, GitHub CLI 2.106.0, and Cline 3.0.76 under `%LOCALAPPDATA%/software-factory/tools`. It uses the release checksums for the Dagu and GitHub CLI archives and the pinned official Cline binary package. It does not create services or change PATH.

```powershell
pwsh -NoProfile -File scripts/Install-Tools.ps1
dotnet build src/Factory.Cli -c Release
pwsh -NoProfile -File scripts/Test-Factory.ps1 -GatewayRoot C:/data/git/chatgpt-gateway
pwsh -NoProfile -File scripts/Test-GatewayReadiness.ps1
pwsh -NoProfile -File scripts/Test-Plan.ps1
pwsh -NoProfile -File scripts/Test-Approval.ps1
```

The Gateway checkout must contain the factory transport and have its Node dependencies installed. The smoke launches a mock Gateway on a temporary loopback port and stops it after the run. Plan tests use synthetic data. The authenticated approval test starts an isolated Dagu server and removes its temporary state after verification.

## Run locally

- `dotnet src/Factory.Cli/bin/Release/net10.0/factory.dll doctor` reports observed versions and local Gateway readiness. Set `FACTORY_GATEWAY_URL` to the running factory Gateway's loopback `/v1` address. The default is `http://127.0.0.1:18790/v1`. Set `FACTORY_GATEWAY_TOKEN` to an issued local worker key so the check can verify authentication. The output reports connectivity, authentication, client isolation, supported transport features and observed availability. Exit 0 for unattended readiness requires an authorized programmatic adapter with recent verification. The smoke workflow uses an explicit test-only flag and preserves the distinction from live readiness.
- `dotnet src/Factory.Cli/bin/Release/net10.0/factory.dll resources check` samples physical RAM, commit headroom and system-wide commit peak. It reports deferral when remaining physical or commit memory is below 4096 MiB. Future worker admission must also account for reservations, CPU and exclusive resources.
- `pwsh -NoProfile -File scripts/Start-Dagu.ps1` starts Dagu on demand at [127.0.0.1:18791](http://127.0.0.1:18791). On first use, set up the local administrator. The configuration binds IPv4 loopback, requires builtin authentication, and disables the distributed coordinator. Stop it with Ctrl+C. Run state and logs live under `%LOCALAPPDATA%/software-factory/dagu`.
- To review a plan, set `FACTORY_PLAN_PATH` and `FACTORY_PROJECT_PROFILE` to local files outside version-controlled sources before starting Dagu. The [plan](templates/plan.example.json) and [profile](templates/project-profile.example.json) are examples. Use an operator-controlled profile with a verified base commit. Start **validate-plan**, review the plan file, and enter the SHA-256 observed in the validation step. Dagu confirms that the current file, the validated revision and the approval digest agree. This workflow only verifies a local plan.

CLI exit codes are 0 for success, 2 for unknown commands, 20 for blocked or unavailable prerequisites, 21 for cancelled diagnostics, and 22 for invalid plans or approval mismatches. JSON results include a stable status code. Dagu manages the workflow state and approval history.

## Live integration

The default Gateway supports user-driven interactive Cline and Continue with distinct local keys and no upstream API credential. For unattended workflows, choose an authorized programmatic backend and verify Cline's provider, session state and cancellation against the Gateway. Keep any provider credentials inside the Gateway. See the [unified Gateway revision](docs/Gateway_Architecture_Revision.md). GitHub integration requires an authenticated CLI and an owner-approved disposable repository and Project before exercising issue or PR writes. A human authorizes integration and release.
