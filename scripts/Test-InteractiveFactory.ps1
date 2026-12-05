
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$dagu = Join-Path $env:LOCALAPPDATA 'software-factory/tools/dagu-2.27.0/dagu.exe'
$state = Join-Path ([IO.Path]::GetTempPath()) ('factory-ide-' + [Guid]::NewGuid().ToString('N'))
$server = $null
$gatewayFixture = $null
[void][IO.Directory]::CreateDirectory($state)
$config = Join-Path $root 'config/dagu.yaml'

function Invoke-Factory([string] $command, [string] $run, [string] $failure) {
    $output = & dotnet $factory run $command $run
    $status = $LASTEXITCODE
    $value = $output | ConvertFrom-Json
    if ($failure) {
        if ($status -eq 0 -or $value.code -ne $failure) { throw "Expected $failure for $command on $run. Got $($output -join ' ')." }
    } elseif ($status -ne 0) { throw "Failed $command on $run. Got $($output -join ' ')." }
    $value
}

function Invoke-Git([string] $directory, [string[]] $argv) {
    $result = & git -C $directory @argv
    if ($LASTEXITCODE -ne 0) { throw "Git fixture failed $argv" }
    $result
}

function Commit-Candidate([string] $workspace, [string] $source) {
    Set-Content -LiteralPath (Join-Path $workspace 'check.mjs') $source
    Invoke-Git $workspace @('commit','-am','fixture candidate') | Out-Null
    Invoke-Git $workspace @('rev-parse','HEAD')
}

function Submit-Outcome([string] $run, [string] $handoff, [string] $result, [string] $candidate) {
    $env:FACTORY_HANDOFF_ID = $handoff
    $env:FACTORY_WORKER_OUTCOME = $result
    $env:FACTORY_CANDIDATE_SHA = $candidate
    $env:FACTORY_WORKER_STOPPED = 'true'
    Invoke-Factory report $run
}

function Invoke-Dagu([string] $path, [hashtable] $data) {
    $arguments = @{Uri=($endpoint + $path);Method='Post';Headers=$headers;ContentType='application/json'
        Body=(ConvertTo-Json -InputObject $data -Depth 6 -Compress);TimeoutSec=10;NoProxy=$true}
    Invoke-RestMethod @arguments
}

function Wait-Run([string] $run, [string] $stage, [int] $revision = 0) {
    for ($i = 0; $i -lt 90; $i++) {
        $value = & dotnet $factory run status $run | ConvertFrom-Json
        if ($value.stage -eq $stage -and $value.planRevision -ge $revision) { return $value }
        Start-Sleep -Milliseconds 180
    }
    throw "Dagu run $run did not reach $stage. Last Factory stage was $($value.stage)."
}

function Wait-Node([string] $node) {
    for ($i = 0; $i -lt 80; $i++) {
        $value = Invoke-RestMethod -Uri "$endpoint$dag" -Headers $headers -TimeoutSec 3 -NoProxy
        $item = $value.dagRunDetails.nodes | Where-Object { $_.step.name -eq $node -or $_.step.id -eq $node }
        if ($item.statusLabel -eq 'waiting' -or $item.statusText -eq 'waiting' -or $item.status -eq 'waiting') { return }
        if ($i -eq 3 -and !$item) {
            $status = & $dagu status --dagu-home $daguHome --config $config --run-id $run interactive-ide 2>$null | Out-String
            if ($status -match '(?im)^(Result:\s*)?Waiting\b') { return }
        }
        Start-Sleep -Milliseconds 170
    }
    throw "Dagu step $node did not reach waiting."
}

try {
    $repo = Join-Path $state 'project'
    $remote = Join-Path $state 'origin.git'
    [void][IO.Directory]::CreateDirectory($repo)
    [void][IO.Directory]::CreateDirectory($remote)
    Invoke-Git $remote @('init','--bare','-b','main') | Out-Null
    Invoke-Git $repo @('init','-b','main') | Out-Null
    Invoke-Git $repo @('config','user.email','fixture@example.invalid')
    Invoke-Git $repo @('config','user.name','Factory fixture')
    Invoke-Git $repo @('config','commit.gpgsign','false')
    Invoke-Git $repo @('remote','add','origin',$remote)
    Set-Content -LiteralPath (Join-Path $repo 'check.mjs') 'process.exit(0)'
    Invoke-Git $repo @('add','check.mjs')
    Invoke-Git $repo @('commit','-m','base') | Out-Null
    $base = Invoke-Git $repo @('rev-parse','HEAD')
    $dirty = Join-Path $repo 'uncommitted.txt'
    Set-Content -LiteralPath $dirty 'preserve me'

    $env:FACTORY_TEST_MODE = '1'
    $env:FACTORY_TEST_STATE_ROOT = Join-Path $state 'factory'
    $env:FACTORY_TEST_REMOTE_LOG = Join-Path $state 'mock-remote.log'
    $env:FACTORY_TEST_ISSUE_PATH = Join-Path $state 'issue.json'
    $env:FACTORY_REPOSITORY_PATH = $repo
    $env:FACTORY_ISSUE_NUMBER = '7'
    $env:FACTORY_PROJECT_PROFILE = Join-Path $state 'profile.json'
    $env:FACTORY_PLAN_PATH = Join-Path $state 'plan.json'
    $profile = @{
        schemaVersion=1;repository='owner/example';baseCommit=$base;validationProfile='nodejs';resourceClasses=@('local-build')
        execution=@{mode='interactive-ide';maxParallelAgents=1;requirePlanApproval=$true;requireImplementationApproval=$true}
        ide=@{autoOpenWorkspace=$false;reuseWindow=$false}
        validation=@{maxCorrections=1;commands=@(
            @{id='unit';tool='node';arguments=@('check.mjs');timeoutSeconds=10}
            @{id='scaffold-check';tool='node';arguments=@('-e','process.exit(0)');timeoutSeconds=10;whenAny=@('scaffold.txt')}
        )}
        projectContext=@('One isolated worktree');codingStandards=@('Keep source readable');mcpCapabilities=@('Godot','Mobile','Context7')
    }
    $plan = @{
        schemaVersion=1;planId='fixture';repository='owner/example';baseCommit=$base;objective='Validate the implementation workflow'
        items=@(@{key='change';title='Change a fixture';scope=@('check.mjs');acceptanceCriteria=@('The check exits zero')
            dependencies=@();validationProfile='nodejs';resourceClasses=@('local-build');risk='low'})
    }
    @{number=7;title='Interactive test';body='Requirements and acceptance criteria';url='https://github.com/owner/example/issues/7';state='OPEN'} |
        ConvertTo-Json | Set-Content -LiteralPath $env:FACTORY_TEST_ISSUE_PATH
    $plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PLAN_PATH

    $profile.execution.maxParallelAgents = 2
    $profile | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PROJECT_PROFILE
    $null = Invoke-Factory plan 'invalid' 'invalid_execution_profile'
    $profile.execution.maxParallelAgents = 1
    $profile | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PROJECT_PROFILE

    $gatewayLog = Join-Path $state 'gateway.out'
    $gatewayFixturePath = Join-Path $root 'tests/gateway-planning-fixture.mjs'
    $gatewayFixture = Start-Process -FilePath 'node.exe' -ArgumentList @(('"' + $gatewayFixturePath + '"'),('"' + $env:FACTORY_PLAN_PATH + '"')) -WindowStyle Hidden -RedirectStandardOutput $gatewayLog -PassThru
    for ($i = 0; $i -lt 50; $i++) {
        $gatewayPort = (Get-Content -LiteralPath $gatewayLog -Raw -ErrorAction SilentlyContinue) -as [int]
        if ($gatewayPort -gt 0) { break }
        if ($gatewayFixture.HasExited) { throw 'Planning Gateway fixture exited early.' }
        Start-Sleep -Milliseconds 100
    }
    if (!$gatewayPort) { throw 'Planning Gateway fixture not reachable.' }
    $env:FACTORY_GATEWAY_URL = "http://127.0.0.1:$gatewayPort/v1"
    $profile.planningMode = 'gateway'
    $profile | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PROJECT_PROFILE
    $generated = Invoke-Factory plan 'generated'
    if ((Get-Content -LiteralPath $generated.plan -Raw | ConvertFrom-Json).objective -ne $plan.objective) {
        throw 'The keyless mock Gateway response did not become the durable plan.'
    }
    $profile.planningMode = 'manual'
    $profile | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PROJECT_PROFILE
    $env:FACTORY_GATEWAY_URL = $null

    $expected = Invoke-Factory plan 'first'
    $null = Invoke-Factory prepare 'first' 'approval_mismatch'
    $env:APPROVED_PLAN_SHA256 = $expected.planDigest
    $env:VALIDATED_PLAN_SHA256 = $expected.planDigest
    $prepared = Invoke-Factory prepare 'first'
    $prompt = Get-Content -LiteralPath $prepared.handoff.promptPath -Raw
    foreach ($part in @('issue #7','check.mjs','The check exits zero','Godot','Context7','One isolated worktree',$expected.planDigest)) {
        if (!$prompt.Contains($part,[StringComparison]::OrdinalIgnoreCase)) { throw "Prompt is missing $part" }
    }
    if ((Get-Content -LiteralPath $dirty -Raw).Trim() -ne 'preserve me') { throw 'The source working tree changed.' }
    $null = Invoke-Factory start 'first'
    $null = Invoke-Factory plan 'other'
    $second = Invoke-Factory prepare 'other'
    $null = Invoke-Factory start 'other' 'worker_slot_in_use'

    $workspace = $prepared.handoff.workspace
    $candidate = Commit-Candidate $workspace 'process.exit(1)'
    $null = Submit-Outcome 'first' $prepared.handoff.id 'completed' $candidate
    $null = Invoke-Factory report 'first'
    $env:FACTORY_WORKER_NOTES = 'different outcome'
    $null = Invoke-Factory report 'first' 'worker_outcome_conflict'
    $env:FACTORY_WORKER_NOTES = $null
    $failed = Invoke-Factory validate 'first'
    if ($failed.stage -ne 'quality_gate_failed' -or $failed.gates[0].exitCode -ne 1 -or !$failed.gates[1].skipped -or !(Test-Path -LiteralPath $failed.gates[0].log)) {
        throw 'Quality failure evidence was not preserved.'
    }
    $null = Invoke-Factory publish 'first' 'invalid_workflow_transition'
    $null = Invoke-Factory prepare 'first' 'correction_not_requested'
    $env:FACTORY_CORRECTION = '1'
    $corrected = Invoke-Factory prepare 'first'
    $env:FACTORY_CORRECTION = $null
    if ($corrected.handoff.attempt -ne 2 -or !(Get-Content -LiteralPath $corrected.handoff.promptPath -Raw).Contains('unit failed')) {
        throw 'The correction handoff did not contain the failed check.'
    }
    $null = Invoke-Factory start 'first'
    Set-Content -LiteralPath (Join-Path $workspace 'scaffold.txt') 'The correction added a scaffold'
    Invoke-Git $workspace @('add','scaffold.txt')
    $candidate = Commit-Candidate $workspace 'process.exitCode = 0'
    $captured = Submit-Outcome 'first' $corrected.handoff.id 'completed' ''
    if ($captured.outcome.candidate -ne $candidate) { throw 'Factory did not capture the clean worktree candidate.' }
    $success = Invoke-Factory validate 'first'
    if ($success.stage -ne 'waiting_for_final_approval' -or !$success.gates[1].passed -or $success.gates[1].skipped) { throw 'Successful checks did not run the new scaffold gate and wait for review.' }
    $env:FACTORY_CORRECTION = '1'
    $null = Invoke-Factory prepare 'first' 'correction_limit'
    $env:FACTORY_CORRECTION = $null
    $null = Invoke-Factory publish 'first' 'final_approval_mismatch'
    $env:FACTORY_DAGU_EVIDENCE_SHA256 = $success.evidenceDigest
    $env:DAG_RUN_ID = 'unrelated'
    $env:FACTORY_REVIEW_NOTES = 'Reviewed acceptance evidence'
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish'
    $null = Invoke-Factory publish 'first' 'final_approval_mismatch'
    $env:DAG_RUN_ID = 'first'
    $env:FACTORY_DAGU_PUBLICATION_DECISION = $null
    $null = Invoke-Factory publish 'first' 'final_approval_mismatch'
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish'
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish_and_close'
    $env:FACTORY_TEST_DEFAULT_BRANCH = 'release'
    $null = Invoke-Factory publish 'first' 'issue_closure_requires_default_branch'
    if (Test-Path -LiteralPath $env:FACTORY_TEST_REMOTE_LOG) { throw 'The invalid closure target caused a remote side effect.' }
    $env:FACTORY_TEST_DEFAULT_BRANCH = $null
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish'
    $dirtyCandidate = Join-Path $workspace 'uncommitted.txt'
    Set-Content -LiteralPath $dirtyCandidate 'invalid'
    $null = Invoke-Factory publish 'first' 'candidate_changed'
    Remove-Item -LiteralPath $dirtyCandidate
    $verifiedLog = $success.gates[0].log
    $savedLog = [IO.File]::ReadAllBytes($verifiedLog)
    Add-Content -LiteralPath $verifiedLog 'unapproved change'
    $null = Invoke-Factory publish 'first' 'gate_evidence_changed'
    [IO.File]::WriteAllBytes($verifiedLog, $savedLog)
    $env:FACTORY_TEST_ISSUE_UPDATE_FAIL = '1'
    $null = Invoke-Factory publish 'first' 'github_unavailable'
    $env:FACTORY_TEST_ISSUE_UPDATE_FAIL = $null
    $interrupted = Invoke-Factory status 'first'
    if ($interrupted.stage -ne 'creating_pull_request' -or $interrupted.pullRequest.number -ne 42) {
        throw 'The PR identity was lost when issue update failed.'
    }
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish_and_close'
    $null = Invoke-Factory publish 'first' 'final_approval_conflict'
    $env:FACTORY_DAGU_PUBLICATION_DECISION = 'publish'
    $published = Invoke-Factory publish 'first'
    $null = Invoke-Factory publish 'first'
    $referencePr = Join-Path (Split-Path -Parent $success.reviewPath) "approved-pr-$($success.evidenceDigest).md"
    if ((Get-Content -LiteralPath $referencePr -Raw) -match '(?m)^Closes #') { throw 'A reference-only decision created a closing link.' }
    if ($published.stage -ne 'completed' -or $published.closeIssueOnMerge -ne $false -or @(Get-Content -LiteralPath $env:FACTORY_TEST_REMOTE_LOG).Count -ne 2) {
        throw 'Publication replay duplicated a mock side effect.'
    }
    $env:DAG_RUN_ID = $null
    $env:FACTORY_DAGU_EVIDENCE_SHA256 = $null
    $env:FACTORY_DAGU_PUBLICATION_DECISION = $null
    $null = Invoke-Factory start 'other'
    $cancelled = Submit-Outcome 'other' $second.handoff.id 'cancelled' ''
    if ($cancelled.stage -ne 'cancelled') { throw 'Cancellation was not saved.' }
    foreach ($outcome in @{'failed'='implementation_failed';'blocked'='blocked';'changes_requested'='waiting_for_correction'}.GetEnumerator()) {
        $null = Invoke-Factory plan $outcome.Key
        $pass = Invoke-Factory prepare $outcome.Key
        $null = Invoke-Factory start $outcome.Key
        $saved = Submit-Outcome $outcome.Key $pass.handoff.id $outcome.Key ''
        if ($saved.stage -ne $outcome.Value) { throw "Outcome $($outcome.Key) was not saved." }
    }
    'Interactive CLI fixture passed configuration, handoff, restart, reservation, outcomes, correction and publication checks.'

    $daguHome = Join-Path $state 'dagu'
    $socket = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $socket.Start()
    $port = $socket.LocalEndpoint.Port
    $socket.Stop()
    $endpoint = "http://127.0.0.1:$port/api/v1"
    $password = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $forward = @('FACTORY_TEST_MODE','FACTORY_TEST_STATE_ROOT','FACTORY_TEST_ISSUE_PATH','FACTORY_TEST_REMOTE_LOG',
        'FACTORY_CLI_DLL','FACTORY_REPOSITORY_PATH','FACTORY_ISSUE_NUMBER','FACTORY_PROJECT_PROFILE','FACTORY_PLAN_PATH')
    $isolated = @{
        DAGU_HOME=$daguHome; DAGU_HOST='127.0.0.1'; DAGU_PORT=[string]$port; DAGU_AUTH_MODE='builtin'; DAGU_COORDINATOR_ENABLED='false'
        DAGU_AUTH_BUILTIN_INITIAL_ADMIN_USERNAME='ide-fixture'; DAGU_AUTH_BUILTIN_INITIAL_ADMIN_PASSWORD=$password
        DAGU_DAGS_DIR=(Join-Path $root 'workflows'); DAGU_ENV_PASSTHROUGH=($forward -join ',')
        FACTORY_CLI_DLL=$factory; APPROVED_PLAN_SHA256=$null; VALIDATED_PLAN_SHA256=$null; FACTORY_HANDOFF_ID=$null
        APPROVED_EVIDENCE_SHA256=$null; FACTORY_PUBLISH_APPROVED=$null; FACTORY_WORKER_NOTES=$null; FACTORY_WORKER_STOPPED=$null
    }
    $launch = @{FilePath=$dagu;ArgumentList=@('start-all','--config',('"' + $config + '"'))
        Environment=$isolated;WindowStyle='Hidden';RedirectStandardOutput=(Join-Path $state 'dagu.out')
        RedirectStandardError=(Join-Path $state 'dagu.err');PassThru=$true}
    $server = Start-Process @launch
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        if ($server.HasExited) { throw 'The isolated interactive Dagu server exited early.' }
        try {
            $probe = Invoke-WebRequest -Uri "$endpoint/dags" -SkipHttpErrorCheck -TimeoutSec 1 -NoProxy
            if ($probe.StatusCode -eq 401) { $ready = $true; break }
        } catch {}
        Start-Sleep -Milliseconds 200
    }
    if (!$ready) { throw 'The Dagu server was unavailable.' }
    $headers = @{}
    $login = Invoke-Dagu '/auth/login' @{username='ide-fixture';password=$password}
    $headers = @{Authorization=('Bearer ' + $login.token)}

    $run = (Invoke-Dagu '/dags/interactive-ide/start' @{}).dagRunId
    $dag = "/dag-runs/interactive-ide/$run"
    $pending = Wait-Run $run 'waiting_for_plan_approval'
    Wait-Node 'plan'
    $plan.objective = 'Revised objective after fixture feedback'
    $plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $env:FACTORY_PLAN_PATH
    $null = Invoke-Dagu "$dag/steps/plan/push-back" @{inputs=@{FACTORY_PLAN_REVIEW_NOTE='Revise the plan';FEEDBACK='Use the revised fixture objective'}}
    $pending = Wait-Run $run 'waiting_for_plan_approval' 2
    Wait-Node 'plan'
    $null = Invoke-Dagu "$dag/steps/plan/approve" @{inputs=@{FACTORY_PLAN_REVIEW_NOTE='Reviewed the revised plan'}}
    $hand = Wait-Run $run 'waiting_for_ide_worker'
    Wait-Node 'worker_outcome'
    $null = Invoke-Factory start $run
    $sha = Commit-Candidate $hand.handoff.workspace 'process.exit(1)'
    $null = Invoke-Dagu "$dag/human-tasks/worker_outcome/complete" @{outcome='completed';stopped=$true;notes='First attempt'}
    $null = Wait-Run $run 'quality_gate_failed'
    Wait-Node 'final_approval'
    $null = Invoke-Dagu "$dag/human-tasks/final_approval/push-back" @{FEEDBACK='Make the unit gate pass'}
    $hand = Wait-Run $run 'waiting_for_ide_worker'
    if ($hand.handoff.attempt -ne 2) { throw 'The Dagu correction did not create a second handoff.' }
    Wait-Node 'worker_outcome'
    $null = Invoke-Factory start $run
    $sha = Commit-Candidate $hand.handoff.workspace 'process.exitCode = 0'
    $null = Invoke-Dagu "$dag/human-tasks/worker_outcome/complete" @{outcome='completed';stopped=$true;notes='Fixed'}
    $review = Wait-Run $run 'waiting_for_final_approval'
    if ($review.outcome.candidate -ne $sha) { throw 'The final review is bound to a different commit.' }
    Wait-Node 'final_approval'
    $null = Invoke-Dagu "$dag/human-tasks/final_approval/complete" @{decision='publish_and_close';notes='Reviewed corrected candidate resolving the issue'}
    $done = Wait-Run $run 'completed'
    if ($done.pullRequest.number -ne 42 -or !$done.closeIssueOnMerge) { throw 'The mock PR or issue closure choice was not persisted.' }
    $closingPr = Join-Path (Split-Path -Parent $review.reviewPath) "approved-pr-$($review.evidenceDigest).md"
    if ((Get-Content -LiteralPath $closingPr -Raw) -notmatch '\ACloses #7\r?\n') { throw 'The approved closing link is missing from the PR body.' }
    if (!(Select-String -LiteralPath $env:FACTORY_TEST_REMOTE_LOG -SimpleMatch 'The PR is set to close this issue when merged into the default branch.' -Quiet)) {
        throw 'The issue comment did not record the approved merge behavior.'
    }
    $rejected = (Invoke-Dagu '/dags/interactive-ide/start' @{}).dagRunId
    $run = $rejected
    $dag = "/dag-runs/interactive-ide/$rejected"
    $null = Wait-Run $rejected 'waiting_for_plan_approval'
    Wait-Node 'plan'
    $null = Invoke-Dagu "$dag/steps/plan/reject" @{reason='Fixture rejects before workspace preparation'}
    $status = & $dagu status --dagu-home $daguHome --config $config --run-id $rejected interactive-ide 2>$null | Out-String
    if ($status -notmatch '(?im)^(Result:\s*)?Rejected\b') { throw "Dagu did not persist rejection. $status" }
    $result = Invoke-Factory status $rejected
    if ($result.handoff -or $result.planApproved) { throw 'A rejected run prepared a worktree.' }
    $null = Invoke-Factory prepare $rejected 'approval_mismatch'
    'Dagu interactive fixture passed plan revision, rejection, resume, correction, final approval and publication.'
} finally {
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    if ($gatewayFixture -and !$gatewayFixture.HasExited) { Stop-Process -Id $gatewayFixture.Id; $gatewayFixture.WaitForExit() }
    if ($Error.Count -gt 0 -and $env:FACTORY_KEEP_FIXTURE -eq '1') {
        Write-Host "Fixture retained at $state"
    } else {
        $full = [IO.Path]::GetFullPath($state)
        $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if ($full.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $full) -match '^factory-ide-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $full -Recurse -Force
        }
    }
}
