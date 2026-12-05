
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$daguExe = Join-Path $env:LOCALAPPDATA 'software-factory/tools/dagu-2.27.0/dagu.exe'
$state = Join-Path ([IO.Path]::GetTempPath()) ('factory-goal-' + [guid]::NewGuid().ToString('N'))
$server = $null
$passed = $false
[void][IO.Directory]::CreateDirectory($state)

function Assert($condition, [string] $message) { if (!$condition) { throw $message } }
function Factory([string[]] $argv, [string] $expectedError) {
    $raw = & dotnet $factory @argv
    $exit = $LASTEXITCODE
    $value = $raw | ConvertFrom-Json
    if ($expectedError) { Assert ($exit -ne 0 -and $value.code -eq $expectedError) "Expected $expectedError for $argv, got $raw" }
    else { Assert ($exit -eq 0) "Factory $argv failed: $raw" }
    $value
}
function Git([string] $directory, [string[]] $argv) {
    $raw = & git.exe -C $directory @argv
    Assert ($LASTEXITCODE -eq 0) "Git $argv failed."
    $raw
}
function Save-Json($value, [string] $path) { $value | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $path }
function Api([string] $path, [hashtable] $body) {
    $params = @{Uri="$endpoint$path";Headers=$script:headers;TimeoutSec=8;NoProxy=$true}
    if ($null -ne $body) { $params.Method='Post'; $params.ContentType='application/json'; $params.Body=ConvertTo-Json -InputObject $body -Depth 10 -Compress }
    Invoke-RestMethod @params
}
function Start-Server {
    $script:headers = @{}
    $launch = @{
        FilePath=$daguExe;ArgumentList=@('start-all','--config',('"' + $config + '"'));Environment=$isolated
        WindowStyle='Hidden';RedirectStandardOutput=(Join-Path $state 'dagu.out')
        RedirectStandardError=(Join-Path $state 'dagu.err');PassThru=$true
    }
    $script:server = Start-Process @launch
    for ($i=0; $i -lt 60; $i++) {
        Assert (!$server.HasExited) "Isolated Dagu exited. Inspect $state."
        try { if ((Invoke-WebRequest -Uri "$endpoint/dags" -SkipHttpErrorCheck -TimeoutSec 1 -NoProxy).StatusCode -eq 401) { break } } catch {}
        Start-Sleep -Milliseconds 220
    }
    $login = Api '/auth/login' @{username='goal-fixture';password=$password}
    $script:headers = @{Authorization=('Bearer ' + $login.token)}
    # An abrupt Windows restart can leave the previous scheduler lease for 30 seconds.
    for ($i=0; $i -lt 120; $i++) {
        Assert (!$server.HasExited) "Isolated Dagu exited before acquiring its scheduler lease."
        if (Select-String -LiteralPath (Join-Path $state 'dagu.err') -SimpleMatch 'Scheduler started' -Quiet) { return }
        Start-Sleep -Milliseconds 450
    }
    throw 'Dagu did not recover its scheduler lease after restart.'
}
function Stop-Server {
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
}
function Wait-Node([string] $path, [string] $step, [string] $status = 'waiting') {
    for ($i=0; $i -lt 75; $i++) {
        try {
            $details = (Api $path).dagRunDetails
            $node = $details.nodes | Where-Object { $_.step.name -eq $step -or $_.step.id -eq $step }
            if ($node.statusLabel -eq $status -or $node.statusText -eq $status -or $node.status -eq $status) { return }
            if ($details.statusLabel -in @('failed','rejected','aborted') -and $details.statusLabel -ne $status) { break }
        } catch {}
        Start-Sleep -Milliseconds 240
    }
    throw "Run $path did not reach $status at $step. Node states: $(($details.nodes | ForEach-Object { "$($_.step.name)=$($_.statusLabel) $($_.error)" }) -join "; ")"
}
function Reconcile {
    $result = Factory @('goal','reconcile')
    Assert ($result.failures.Count -eq 0) "Unexpected reconcile failure: $($result.failures | ConvertTo-Json -Compress)"
    $result
}
function Issue-Count {
    if (!(Test-Path -LiteralPath $issues)) { return 0 }
    @(Get-Content -LiteralPath $issues -Raw | ConvertFrom-Json).Count
}
function Ticket([string] $key, [string[]] $predecessors = @(), [bool] $visual = $false) {
    $value = @{
        key=$key; title="Implement $key"; description="Make the $key change.";scope=@("Implement $key acceptance")
        acceptanceCriteria=@("$key passes the fixture");dependencies=$predecessors;priority=2;complexity='small';risk='low'
    }
    if ($visual) { $value.manualAcceptance = @('Inspect the output visually') }
    $value
}
function Goal([string] $id) { Factory @('goal','status',$id) }
function Start-Goal([string] $title, [string] $planning = 'project', [string] $description = 'Make a testable change.') {
    $params = ConvertTo-Json -InputObject @{
        project='fixture';title=$title;description=$description
        constraints='Keep local edits';acceptance='Pass deterministic tests';priority='high';planning=$planning
    } -Compress
    (Api '/dags/goal-intake/start' @{params=$params}).dagRunId
}

try {
    $repo = Join-Path $state 'repo'
    $origin = Join-Path $state 'origin.git'
    $workflows = Join-Path $state 'workflows'
    [void][IO.Directory]::CreateDirectory($repo)
    [void][IO.Directory]::CreateDirectory($origin)
    [void][IO.Directory]::CreateDirectory($workflows)
    Git $origin @('init','--bare','-b','integration') | Out-Null
    Git $repo @('init','-b','integration') | Out-Null
    Git $repo @('config','user.email','fixture@example.invalid')
    Git $repo @('config','user.name','Factory fixture')
    Git $repo @('config','commit.gpgsign','false')
    Git $repo @('remote','add','origin',$origin)
    Set-Content -LiteralPath (Join-Path $repo 'README.md') '# Integration fixture'
    Git $repo @('add','README.md')
    Git $repo @('commit','-m','base') | Out-Null
    Git $repo @('push','origin','integration')
    $base = Git $repo @('rev-parse','HEAD')
    Set-Content -LiteralPath (Join-Path $repo 'uncommitted.txt') 'preserve dirty checkout'

    $env:FACTORY_TEST_MODE = '1'
    $env:FACTORY_TEST_STATE_ROOT = Join-Path $state 'factory'
    $env:FACTORY_TEST_REMOTE_LOG = Join-Path $state 'publication.log'
    $env:FACTORY_TEST_PROPOSAL_PATH = Join-Path $state 'proposal.json'
    $env:FACTORY_TEST_DAGU_HOME = Join-Path $state 'dagu'
    $config = Join-Path $root 'config/dagu.yaml'
    $env:FACTORY_DAGU_CONFIG = $config
    $env:FACTORY_DAGU_WORKFLOWS = $workflows
    $env:FACTORY_TEST_DEFAULT_BRANCH = 'integration'
    $env:DAGU_DAGS_DIR = $workflows
    $issues = Join-Path $env:FACTORY_TEST_STATE_ROOT 'fixture-goal-issues.json'
    $projectFile = Join-Path $state 'project.json'
    Save-Json @{
        schemaVersion=1;id='fixture';name='Factory goal fixture';localPath=$repo;repository='owner/goal-fixture'
        baseBranch='integration';validationProfile='nodejs';resourceClasses=@('local-build');planningMode='mock'
        documentPaths=@('README.md');codingStandards=@('Use deterministic tests');mcpCapabilities=@('Godot','Mobile')
        validation=@{maxCorrections=1;commands=@(@{id='diff-check';tool='git';arguments=@('diff','--check','HEAD^','HEAD');timeoutSeconds=15})}
        requireIssueClosure=$true
    } $projectFile
    $null = Factory @('project','register',$projectFile)
    Assert ((Factory @('project','list')).id -eq 'fixture') 'Registry did not persist.'
    $source = Get-Content -LiteralPath (Join-Path $root 'workflows/goal-intake.yaml') -Raw
    $source.Replace('enum: [unregistered]','enum: [fixture]') | Set-Content -LiteralPath (Join-Path $workflows 'goal-intake.yaml')
    Copy-Item -LiteralPath (Join-Path $root 'workflows/interactive-ide.yaml') -Destination $workflows
    # Drive reconciliation explicitly to verify the absence of premature work.
    $source = Get-Content -LiteralPath (Join-Path $root 'workflows/goal-reconcile.yaml') -Raw
    ($source -split '\r?\n' | Where-Object { $_ -notlike 'schedule:*' }) -join [char]10 |
        Set-Content -LiteralPath (Join-Path $workflows 'goal-reconcile.yaml')
    $proposal = @{schemaVersion=1;summary='Fixture summary';approach='Implement the dependency chain';tickets=@(
        (Ticket 'verify' @('draw')), (Ticket 'draw' @('prepare') $true), (Ticket 'prepare'))}
    Save-Json $proposal $env:FACTORY_TEST_PROPOSAL_PATH

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    $endpoint = "http://127.0.0.1:$port/api/v1"
    $password = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $forward = @('FACTORY_CLI_DLL','FACTORY_TEST_MODE','FACTORY_TEST_STATE_ROOT','FACTORY_TEST_REMOTE_LOG','FACTORY_TEST_PROPOSAL_PATH',
        'FACTORY_TEST_DAGU_HOME','FACTORY_DAGU_CONFIG','FACTORY_DAGU_WORKFLOWS','FACTORY_TEST_DEFAULT_BRANCH','FACTORY_GATEWAY_URL')
    $isolated = @{
        DAGU_HOME=$env:FACTORY_TEST_DAGU_HOME;DAGU_HOST='127.0.0.1';DAGU_PORT=[string]$port;DAGU_AUTH_MODE='builtin'
        DAGU_AUTH_BUILTIN_INITIAL_ADMIN_USERNAME='goal-fixture';DAGU_AUTH_BUILTIN_INITIAL_ADMIN_PASSWORD=$password
        DAGU_DAGS_DIR=$workflows;DAGU_COORDINATOR_ENABLED='false';DAGU_ENV_PASSTHROUGH=($forward -join ',')
        FACTORY_CLI_DLL=$factory;FACTORY_GATEWAY_URL='http://127.0.0.1:1/v1'
    }
    Start-Server
    $longDescription = "Goal requirements.$([char]10)" + ('Check <input> & <output>. ' * 1800) + 'Last requirement.'
    $goalId = Start-Goal 'Draw a horse' -description $longDescription
    $goalDag = "/dag-runs/goal-intake/$goalId"
    $goalDir = Join-Path $env:FACTORY_TEST_STATE_ROOT "goals/$goalId"
    Wait-Node $goalDag 'generated_planner_input'
    Assert ((Api "$goalDag/artifacts").items.name -contains 'planning-prompt.md') 'The planning prompt is missing from Dagu artifacts.'
    $saved = Get-Content -LiteralPath (Join-Path $goalDir 'goal.json') -Raw | ConvertFrom-Json
    Assert ($saved.baseCommit -eq $base -and $saved.description -ceq $longDescription -and $saved.context.Contains('Integration fixture')) 'Dagu intake lost project context or part of the long goal description.'
    Assert ((Get-Content -LiteralPath (Join-Path $repo 'uncommitted.txt') -Raw).Trim() -eq 'preserve dirty checkout') 'Goal intake modified a dirty checkout.'
    $null = Api "$goalDag/human-tasks/generated_planner_input/complete" @{proposal=''}
    Wait-Node $goalDag 'proposal_approval'
    Assert ((Issue-Count) -eq 0) 'Issues were created before approval.'
    $revised = $proposal.Clone()
    $revised.summary = 'Revised ticket proposal'
    $null = Api "$goalDag/human-tasks/proposal_approval/push-back" @{FEEDBACK='Improve acceptance criteria'}
    Wait-Node $goalDag 'generated_planner_input'
    $null = Api "$goalDag/human-tasks/generated_planner_input/complete" @{proposal=(ConvertTo-Json -InputObject $revised -Depth 10 -Compress)}
    Wait-Node $goalDag 'proposal_approval'
    Assert ((Goal $goalId).revision -eq 2) 'Dagu proposal revision did not persist.'
    $null = Api "$goalDag/human-tasks/proposal_approval/complete" @{decision='approve';notes='Reviewed revised tickets'}
    for ($i=0; $i -lt 40 -and (Goal $goalId).stage -ne 'executing'; $i++) { Start-Sleep -Milliseconds 200 }
    $goal = Goal $goalId
    Assert ($goal.stage -eq 'executing' -and $goal.approval.reviewNote -eq 'Reviewed revised tickets' -and (Issue-Count) -eq 3) 'Dagu did not create the three approved issues.'
    Assert (($goal.tickets.key -join ',') -eq 'prepare,draw,verify') 'Dependencies did not determine ticket order.'
    $null = Api '/dags/goal-reconcile/start' @{}
    for ($i=0; $i -lt 40 -and !$goal.tickets[0].runId; $i++) { Start-Sleep -Milliseconds 200; $goal = Goal $goalId }
    $path = "/dag-runs/interactive-ide/$($goal.tickets[0].runId)"
    Wait-Node $path 'plan'
    Assert (!$goal.tickets[1].runId) 'A dependent ticket started before its prerequisite.'

    $previous = $base
    for ($i=0; $i -lt 3; $i++) {
        $item = (Goal $goalId).tickets[$i]
        $run = $item.runId
        $path = "/dag-runs/interactive-ide/$run"
        Wait-Node $path 'plan'
        $manifest = Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "runs/$run/ticket-manifest.json") -Raw | ConvertFrom-Json
        $profile = Get-Content -LiteralPath $manifest.profilePath -Raw | ConvertFrom-Json
        Assert ($profile.baseCommit -eq $previous) "Ticket $run was based on the wrong revision."
        $null = Api "$path/steps/plan/approve" @{inputs=@{FACTORY_PLAN_REVIEW_NOTE='Reviewed generated ticket plan'}}
        Wait-Node $path 'worker_outcome'
        if ($i -eq 0) {
            Stop-Server
            Start-Server
            Wait-Node $path 'worker_outcome'
        }
        $working = Factory @('run','status',$run)
        Assert ($working.stage -eq 'implementation_in_progress' -and $working.goal -eq $goalId) 'Manifest did not reserve and bind the worker.'
        $workerPrompt = Get-Content -LiteralPath $working.handoff.promptPath -Raw
        Assert ($workerPrompt.Contains('Integration fixture') -and $workerPrompt.Contains($longDescription)) 'Cline prompt lost the long goal description or project context.'
        Set-Content -LiteralPath (Join-Path $working.handoff.workspace "$($item.key).txt") 'fixture change'
        Git $working.handoff.workspace @('add','.')
        Git $working.handoff.workspace @('commit','-m','fixture candidate') | Out-Null
        $head = Git $working.handoff.workspace @('rev-parse','HEAD')
        $null = Api "$path/human-tasks/worker_outcome/complete" @{outcome='completed';stopped=$true;notes='Fixture completed'}
        Wait-Node $path 'final_approval'
        $review = Factory @('run','status',$run)
        Assert ($review.outcome.candidate -eq $head -and $review.gates[0].passed) 'Quality gates did not attest to the candidate.'
        $null = Api "$path/human-tasks/final_approval/complete" @{decision='publish_and_close';notes='Reviewed acceptance and checks';manualAccepted=($i -eq 1)}
        $finished = $null
        for ($attempt=0; $attempt -lt 40; $attempt++) {
            $finished = Factory @('run','status',$run)
            if ($finished.stage -eq 'completed') { break }
            Start-Sleep -Milliseconds 200
        }
        Assert ($finished.stage -eq 'completed' -and $finished.pullRequest.number) 'The fixture draft PR was not published.'
        $null = Reconcile
        $pending = Goal $goalId
        Assert ($pending.tickets[$i].stage -eq 'waiting_for_merge' -and ($i -eq 2 -or !$pending.tickets[$i+1].runId)) 'Reconciliation treated PR publication as merge.'
        Git $working.handoff.workspace @('push','origin',($head + ':refs/heads/integration'))
        $updates = @(Get-Content -LiteralPath $issues -Raw | ConvertFrom-Json)
        ($updates | Where-Object number -eq $item.number).state = 'CLOSED'
        Save-Json $updates $issues
        Save-Json @{state='MERGED';headRefOid=$head;baseRefName='integration';mergeCommit=@{oid=$head}} (
            Join-Path $env:FACTORY_TEST_STATE_ROOT "fixture-merge-$($finished.pullRequest.number).json")
        $null = Reconcile
        $null = Reconcile
        $previous = $head
    }
    Assert ((Goal $goalId).stage -eq 'completed') 'The final goal did not complete after all merges.'
    'Native Dagu intake, push-back and approval, root queue, restart, handoff, visual acceptance, and sequential merge fixtures passed.'

    $fallback = Start-Goal 'Check supervised planner fallback' 'gateway'
    $fallbackDag = "/dag-runs/goal-intake/$fallback"
    Wait-Node $fallbackDag 'planner_input'
    $blankRejected = $false
    try { $null = Api "$fallbackDag/human-tasks/planner_input/complete" @{proposal=''} }
    catch {
        if ([int]$_.Exception.Response.StatusCode -notin 400, 422) { throw }
        $blankRejected = $true
    }
    Assert $blankRejected 'An empty supervised response was accepted.'
    Wait-Node $fallbackDag 'planner_input'
    Assert ((Goal $fallback).stage -eq 'planning_blocked') 'Unavailable automated planning did not expose the supervised fallback.'
    $single = @{schemaVersion=1;summary='One ticket';approach='One task';tickets=@((Ticket 'one'))}
    $null = Api "$fallbackDag/human-tasks/planner_input/complete" @{proposal=(ConvertTo-Json -InputObject $single -Depth 10 -Compress)}
    Wait-Node $fallbackDag 'proposal_approval'
    Assert ((Issue-Count) -eq 3) 'Fallback produced an issue before approval.'
    $null = Api "$fallbackDag/human-tasks/proposal_approval/complete" @{decision='reject';notes='Check cancellation before issue writes'}
    for ($i=0; $i -lt 40 -and (Goal $fallback).stage -ne 'cancelled'; $i++) { Start-Sleep -Milliseconds 200 }
    Assert ((Goal $fallback).stage -eq 'cancelled' -and (Issue-Count) -eq 3) 'Dagu rejection was not recorded safely.'

    $env:DAG_RUN_ID = 'lost-reply'
    $env:FACTORY_GOAL_PROJECT = 'fixture'
    $env:FACTORY_GOAL_TITLE = 'Interrupted issue write'
    $env:FACTORY_GOAL_DESCRIPTION = 'Create one fixture issue exactly once.'
    $env:FACTORY_GOAL_PLANNING = 'interactive'
    $batch = @{schemaVersion=1;summary='Two tickets';approach='Publish in dependency order';tickets=@((Ticket 'first'),(Ticket 'second' @('first')))}
    $env:FACTORY_GOAL_PROPOSAL = ConvertTo-Json -InputObject $batch -Depth 10 -Compress
    $null = Factory @('goal','init')
    $null = Factory @('goal','plan')
    $null = Factory @('goal','propose')
    $env:FACTORY_GOAL_REVIEW_NOTE = 'Fixture approval boundary'
    $env:FACTORY_GOAL_DECISION = 'approve'
    $null = Factory @('goal','publish') 'goal_approval_mismatch'
    $record = Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT 'goals/lost-reply/goal.json') -Raw | ConvertFrom-Json
    $env:FACTORY_DAGU_GOAL_DIGEST = $record.proposalDigest
    $env:FACTORY_TEST_LOST_ISSUE_REPLY = 'second'
    $null = Factory @('goal','publish') 'issue_outcome_unknown'
    Assert ((Issue-Count) -eq 5) 'The fixture did not simulate a remote issue write.'
    $null = Factory @('goal','publish')
    $null = Factory @('goal','publish')
    Assert ((Issue-Count) -eq 5) 'Retry duplicated a GitHub issue.'
    'Supervised Gateway fallback, Dagu rejection, approval binding and lost issue response recovery passed.'
    $seededIssue = @{
        number=16;title='Existing issue intake'
        body="Original issue requirements.$([char]10)" + ('Check <input> & <output>. ' * 1700) + 'Last issue requirement.'
        url='https://github.com/owner/goal-fixture/issues/16';state='OPEN'
    }
    Save-Json (@(Get-Content -LiteralPath $issues -Raw | ConvertFrom-Json) + $seededIssue) $issues
    $beforeIntake = Get-Content -LiteralPath $issues -Raw
    $refresh = Factory @('project','refresh-issues')
    Assert ($refresh.openIssueCount -eq 3 -and $refresh.failures.Count -eq 0) 'Open issue choices were not refreshed.'
    $params = ConvertTo-Json -InputObject @{
        project='fixture';existingIssue='owner/goal-fixture#16 | Existing issue intake'
    } -Compress
    $reuse = (Api '/dags/goal-intake/start' @{params=$params}).dagRunId
    $reuseDag = "/dag-runs/goal-intake/$reuse"
    Wait-Node $reuseDag 'proposal_approval'
    $reuseDir = Join-Path $env:FACTORY_TEST_STATE_ROOT "goals/$reuse"
    Assert (!(Test-Path -LiteralPath (Join-Path $reuseDir 'planner-1.md'))) 'Existing issue intake unexpectedly created a planner prompt.'
    $draft = Factory @('goal','draft-issue',$reuse)
    Assert ($draft.tickets.Count -eq 1 -and $draft.tickets[0].key -eq 'issue-16') 'The issue draft did not identify the selected ticket.'
    $null = Api "$reuseDag/human-tasks/proposal_approval/push-back" @{FEEDBACK='Keep the existing public interface.'}
    for ($i=0; $i -lt 40 -and (Goal $reuse).revision -ne 2; $i++) { Start-Sleep -Milliseconds 200 }
    Wait-Node $reuseDag 'proposal_approval'
    $revisedProposal = Get-Content -LiteralPath (Join-Path $reuseDir 'proposal-2.json') -Raw | ConvertFrom-Json
    Assert ($revisedProposal.tickets[0].description.Contains('Keep the existing public interface.')) 'Existing issue revision did not carry operator feedback into the approved objective.'
    Assert ((Get-Content -LiteralPath $issues -Raw) -ceq $beforeIntake) 'Goal intake changed GitHub issues before approval.'
    $null = Api "$reuseDag/human-tasks/proposal_approval/complete" @{decision='approve';notes='Approve planning for original issue'}
    for ($i=0; $i -lt 40 -and (Goal $reuse).stage -ne 'executing'; $i++) { Start-Sleep -Milliseconds 200 }
    $linked = Goal $reuse
    Assert ($linked.stage -eq 'executing' -and $linked.tickets[0].number -eq 16) 'The approved goal did not link the selected issue.'
    $approvedGoal = Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "goals/$reuse/goal.json") -Raw | ConvertFrom-Json
    Assert ($approvedGoal.tickets[0].issue.body -ceq $seededIssue.body) 'Approval did not preserve the selected issue body.'
    Assert ((Get-Content -LiteralPath $issues -Raw) -ceq $beforeIntake) 'Existing issue intake edited or duplicated the GitHub issue.'
    'Existing issue selection, planning and original issue reuse passed.'
    $passed = $true
} finally {
    Stop-Server
    if (!$passed -and $env:FACTORY_KEEP_FIXTURE -eq '1') {
        Write-Host "Fixture retained at $state"
    } else {
        $full = [IO.Path]::GetFullPath($state)
        $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if ($full.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $full) -match '^factory-goal-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $full -Recurse -Force
        }
    }
}
