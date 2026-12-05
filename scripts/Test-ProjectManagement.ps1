
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$dagu = Join-Path $env:LOCALAPPDATA 'software-factory/tools/dagu-2.27.0/dagu.exe'
$config = Join-Path $root 'config/dagu.yaml'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('factory-projects-' + [guid]::NewGuid().ToString('N'))
$server = $null
$passed = $false
[void][IO.Directory]::CreateDirectory($fixture)

function Assert($condition, [string] $message) {
    if (!$condition) { throw $message }
}
function Factory([string[]] $arguments, [string] $expectedError) {
    $text = & dotnet $factory @arguments
    $exit = $LASTEXITCODE
    $data = $text | ConvertFrom-Json
    if ($expectedError) { Assert ($exit -ne 0 -and $data.code -eq $expectedError) "Factory $arguments returned $text." }
    else { Assert ($exit -eq 0) "Factory $arguments returned $text." }
    $data
}
function Git([string] $directory, [string[]] $arguments) {
    $result = & git.exe -C $directory @arguments
    Assert ($LASTEXITCODE -eq 0) "Fixture Git failed: $arguments"
    $result
}
function Api([string] $path, [hashtable] $body) {
    $parameters = @{Uri="$endpoint$path";Headers=$script:headers;TimeoutSec=8;NoProxy=$true}
    if ($null -ne $body) {
        $parameters.Method='Post'
        $parameters.ContentType='application/json'
        $parameters.Body=ConvertTo-Json -InputObject $body -Depth 10 -Compress
    }
    Invoke-RestMethod @parameters
}
function Start-Workflow([string] $name, [hashtable] $parameters) {
    $data = if ($parameters) { @{params=(ConvertTo-Json -InputObject $parameters -Depth 7 -Compress)} } else { @{} }
    (Api "/dags/$name/start" $data).dagRunId
}
function Wait-Step([string] $name, [string] $run, [string] $step, [string] $status) {
    for ($i=0; $i -lt 110; $i++) {
        try {
            $details = (Api "/dag-runs/$name/$run").dagRunDetails
            $node = $details.nodes | Where-Object { $_.step.id -eq $step -or $_.step.name -eq $step }
            if ($node.statusLabel -eq $status) { return $node }
            if ($details.statusLabel -in @('failed','aborted','rejected')) { break }
        } catch {}
        Start-Sleep -Milliseconds 230
    }
    $summary = ($details.nodes | ForEach-Object { "$($_.step.name)=$($_.statusLabel) $($_.error)" }) -join '; '
    throw "Expected $name/$run $step=$status. $summary"
}
function Decision([string] $name, [string] $run, [string] $choice) {
    $null = Api "/dag-runs/$name/$run/human-tasks/approve_change/complete" @{decision=$choice;notes='Checked the fixture preview'}
}
function Step-Result($node) {
    Get-Content -LiteralPath $node.stdout -Raw | ConvertFrom-Json
}
function Seed-Remote([string] $name, [string] $branch) {
    $checkout = Join-Path $fixture "seed-$name"
    $remote = Join-Path $env:FACTORY_TEST_STATE_ROOT "project-fixture-remotes/fixture-owner_$name.git"
    [void][IO.Directory]::CreateDirectory($checkout)
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $remote))
    Git $fixture @('init','--bare',"--initial-branch=$branch",'--',$remote) | Out-Null
    Git $checkout @('init', "--initial-branch=$branch") | Out-Null
    Set-Content -LiteralPath (Join-Path $checkout 'README.md') "# $name"
    Git $checkout @('add','README.md')
    Git $checkout @('-c','user.email=fixture@example.invalid','-c','user.name=Factory fixture','-c','commit.gpgSign=false','commit','-m','Initial fixture') | Out-Null
    Git $checkout @('remote','add','origin',$remote)
    Git $checkout @('push','-u','origin',$branch) | Out-Null
    @{id=3;full_name="fixture-owner/$name";default_branch=$branch;private=$true;description="Existing $name"} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "project-fixture-remotes/fixture-owner_$name.json")
    $checkout
}
function Settings([string] $id, [string] $targetPath) {
    @{id=$id;name='Android Puzzle Demo';repository="fixture-owner/$id";checkoutPath=$targetPath;technology='godot-android';branch='develop'}
}

try {
    $env:FACTORY_TEST_MODE='1'
    $env:FACTORY_TEST_STATE_ROOT=Join-Path $fixture 'state'
    $env:FACTORY_TEST_LOSE_CREATE_REPLY='1'
    $env:FACTORY_WORKFLOW_SOURCE=Join-Path $root 'workflows'
    $env:FACTORY_DAGU_WORKFLOWS=Join-Path $fixture 'workflows'
    $env:DAGU_DAGS_DIR=$env:FACTORY_DAGU_WORKFLOWS
    $env:DAGU_HOME=Join-Path $fixture 'dagu'
    $env:FACTORY_CLI_DLL=$factory
    $env:FACTORY_DAGU_CONFIG=$config
    $env:DAGU_ENV_PASSTHROUGH='FACTORY_CLI_DLL,FACTORY_TEST_MODE,FACTORY_TEST_STATE_ROOT,FACTORY_TEST_LOSE_CREATE_REPLY,FACTORY_WORKFLOW_SOURCE,FACTORY_DAGU_WORKFLOWS,FACTORY_DAGU_CONFIG'
    [void][IO.Directory]::CreateDirectory($env:DAGU_DAGS_DIR)
    foreach ($name in 'create-project','register-project','list-projects') {
        Copy-Item -LiteralPath (Join-Path $env:FACTORY_WORKFLOW_SOURCE "$name.yaml") -Destination $env:DAGU_DAGS_DIR
    }
    $null = Factory @('project','refresh')
    $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start()
    $port=$listener.LocalEndpoint.Port
    $listener.Stop()
    $endpoint="http://127.0.0.1:$port/api/v1"
    $password=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $launch=@{
        FilePath=$dagu;ArgumentList=@('start-all','--config',('"' + $config + '"'));WindowStyle='Hidden';PassThru=$true
        Environment=@{DAGU_HOST='127.0.0.1';DAGU_PORT=[string]$port;DAGU_AUTH_MODE='builtin';DAGU_COORDINATOR_ENABLED='false';
            DAGU_AUTH_BUILTIN_INITIAL_ADMIN_USERNAME='project-fixture'; DAGU_AUTH_BUILTIN_INITIAL_ADMIN_PASSWORD=$password}
        RedirectStandardOutput=(Join-Path $fixture 'dagu.out');RedirectStandardError=(Join-Path $fixture 'dagu.err')
    }
    $server = Start-Process @launch
    for ($i=0; $i -lt 60; $i++) {
        Assert (!$server.HasExited) 'The isolated Dagu server exited.'
        try { if ((Invoke-WebRequest -Uri "$endpoint/dags" -SkipHttpErrorCheck -NoProxy -TimeoutSec 1).StatusCode -eq 401) { break } } catch {}
        Start-Sleep -Milliseconds 200
    }
    $script:headers=@{}
    $login=Api '/auth/login' @{username='project-fixture';password=$password}
    $script:headers=@{Authorization=('Bearer ' + $login.token)}

    $new='android-puzzle'
    $checkout=Join-Path $fixture $new
    $remote=Join-Path $env:FACTORY_TEST_STATE_ROOT "project-fixture-remotes/fixture-owner_$new.git"
    $create=Start-Workflow 'create-project' (Settings $new $checkout)
    $null=Wait-Step 'create-project' $create 'approve_change' 'waiting'
    $createDir=Join-Path $env:FACTORY_TEST_STATE_ROOT "runs/$create"
    $null=Get-Item -LiteralPath (Join-Path $createDir 'project-preview.md')
    Assert (!(Test-Path $checkout) -and !(Test-Path $remote)) 'Preview changed local or remote state before approval.'
    Assert ((Api "/dag-runs/create-project/$create/artifacts").items.name -contains 'project-preview.md') 'Dagu did not expose the preview artifact.'
    $env:DAG_RUN_ID=$create
    $env:FACTORY_PROJECT_APPROVED_PREVIEW='incorrect'
    $null=Factory @('project','apply') 'project_preview_mismatch'
    $env:DAG_RUN_ID=$null
    $env:FACTORY_PROJECT_APPROVED_PREVIEW=$null
    Decision 'create-project' $create 'approve'
    $failed=Wait-Step 'create-project' $create 'apply' 'failed'
    Assert ((Step-Result $failed).code -eq 'repository_create_unconfirmed') 'Fixture did not lose the remote creation reply.'
    Assert ((Test-Path $remote) -and !(Test-Path $checkout)) 'Fixture did not persist the remote creation independently.'
    $remoteId=(Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "project-fixture-remotes/fixture-owner_$new.json") -Raw | ConvertFrom-Json).id
    & $dagu --context local retry --dagu-home $env:DAGU_HOME --config $config --run-id $create --step apply create-project | Out-Null
    Assert ($LASTEXITCODE -eq 0) 'Native Dagu retry could not reconcile the remote creation.'
    $null=Wait-Step 'create-project' $create 'apply' 'succeeded'
    $projectFile=Join-Path $env:FACTORY_TEST_STATE_ROOT "projects/$new.json"
    $project=Get-Content -LiteralPath $projectFile -Raw | ConvertFrom-Json
    Assert ($project.baseBranch -eq 'develop' -and $project.automation.technology -eq 'godot-android' -and $project.McpCapabilities.Count -eq 3) 'Registration lost technology defaults.'
    Assert ((Test-Path -LiteralPath (Join-Path $checkout 'README.md')) -and !(Test-Path -LiteralPath (Join-Path $checkout 'project.godot'))) 'Bootstrap did not preserve the empty project model.'
    Assert ((Git $checkout @('status','--porcelain=v1')) -eq $null) 'The provisioned repository is dirty.'
    Assert ($remoteId -eq (Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "project-fixture-remotes/fixture-owner_$new.json") -Raw | ConvertFrom-Json).id) 'Retry recreated the GitHub repository.'
    Assert (!$server.HasExited) 'The Dagu server was unexpectedly restarted.'

    $goal=Start-Workflow 'goal-intake' @{project=$new;title='Start the puzzle';description='Build a small puzzle prototype'}
    $null=Wait-Step 'goal-intake' $goal 'planner_input' 'waiting'
    $savedGoal=Join-Path $env:FACTORY_TEST_STATE_ROOT "goals/$goal/goal.json"
    Assert ((Get-Content -LiteralPath $savedGoal -Raw | ConvertFrom-Json).project.name -eq $project.name) 'The native start form did not use the refreshed selector.'

    $change=Start-Workflow 'configure-project' @{id=$new;name='Updated Puzzle Demo';mcpPolicy='none';memory='1024';corrections='2'}
    $null=Wait-Step 'configure-project' $change 'approve_change' 'waiting'
    $preview=Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "runs/$change/project-preview.md") -Raw
    Assert ($preview.Contains('Changed settings:') -and $preview.Contains($project.name) -and $preview.Contains('Updated Puzzle Demo')) 'Configuration difference is missing.'
    Assert ((Get-Content -LiteralPath $projectFile -Raw | ConvertFrom-Json).name -eq $project.name) 'Configuration changed before approval.'
    Decision 'configure-project' $change 'approve'
    $null=Wait-Step 'configure-project' $change 'apply' 'succeeded'
    $updated=Get-Content -LiteralPath $projectFile -Raw | ConvertFrom-Json
    Assert ($updated.name -eq 'Updated Puzzle Demo' -and $updated.minimumAvailablePhysicalMiB -eq 1024 -and $updated.mcpCapabilities.Count -eq 0) 'Approved configuration was not saved.'
    Assert ((Get-Content -LiteralPath $savedGoal -Raw | ConvertFrom-Json).project.name -eq $project.name) 'Configuration changed an active goal snapshot.'

    $dup=Start-Workflow 'create-project' (Settings $new (Join-Path $fixture 'different'))
    $node=Wait-Step 'create-project' $dup 'preview' 'failed'
    Assert ((Step-Result $node).code -eq 'duplicate_project_id') 'Duplicate ID was not rejected.'
    $invalid=Start-Workflow 'create-project' (Settings 'invalid-path' ($fixture + '\..\invalid-path'))
    $node=Wait-Step 'create-project' $invalid 'preview' 'failed'
    Assert ((Step-Result $node).code -eq 'invalid_project_path') 'Traversal was not rejected.'
    $invalidRepo=Settings 'invalid-repo' (Join-Path $fixture 'invalid-repo')
    $invalidRepo.repository='https://github.com/fixture-owner/invalid-repo'
    $invalid=Start-Workflow 'create-project' $invalidRepo
    $node=Wait-Step 'create-project' $invalid 'preview' 'failed'
    Assert ((Step-Result $node).code -eq 'invalid_github_repository') 'An invalid GitHub identity was not rejected.'

    $localSource=Seed-Remote 'existing-local' 'main'
    $dirty=Join-Path $localSource 'local-notes.txt'
    Set-Content -LiteralPath $dirty 'Keep this uncommitted file'
    $common=@{source='local';id='existing-local';repository='fixture-owner/existing-local';checkoutPath=$localSource;technology='python';documents='README.md'}
    $register=Start-Workflow 'register-project' $common
    $null=Wait-Step 'register-project' $register 'approve_change' 'waiting'
    Decision 'register-project' $register 'approve'
    $null=Wait-Step 'register-project' $register 'apply' 'succeeded'
    Assert ((Get-Content -LiteralPath $dirty -Raw).Trim() -eq 'Keep this uncommitted file') 'Registration changed local contents.'

    $null=Seed-Remote 'existing-import' 'integration'
    $destination=Join-Path $fixture 'imported-checkout'
    $import=Start-Workflow 'register-project' @{source='import';id='existing-import';repository='fixture-owner/existing-import';checkoutPath=$destination;technology='dotnet'}
    $null=Wait-Step 'register-project' $import 'approve_change' 'waiting'
    Assert (!(Test-Path $destination)) 'Import cloned before approval.'
    Decision 'register-project' $import 'approve'
    $null=Wait-Step 'register-project' $import 'apply' 'succeeded'
    Assert ((Git $destination @('symbolic-ref','--short','HEAD')) -eq 'integration') 'Import ignored the remote default branch.'

    $cancelSettings=Settings 'cancel-project' (Join-Path $fixture 'cancel-project')
    $cancelSettings.name='Literal $(echo factory-sentinel) `echo factory-sentinel`'
    $cancel=Start-Workflow 'create-project' $cancelSettings
    $null=Wait-Step 'create-project' $cancel 'approve_change' 'waiting'
    $cancelPreview=Get-Content -LiteralPath (Join-Path $env:FACTORY_TEST_STATE_ROOT "runs/$cancel/project-change.json") -Raw | ConvertFrom-Json
    Assert ($cancelPreview.project.name -eq $cancelSettings.name) 'Native form input was interpreted instead of stored as literal text.'
    Decision 'create-project' $cancel 'cancel'
    $node=Wait-Step 'create-project' $cancel 'apply' 'succeeded'
    Assert ((Step-Result $node).stage -eq 'cancelled' -and !(Test-Path (Join-Path $fixture 'cancel-project'))) 'Cancel performed provisioning.'

    $list=Start-Workflow 'list-projects' @{}
    $node=Wait-Step 'list-projects' $list 'projects' 'succeeded'
    $catalog=Step-Result $node
    Assert ($catalog.Count -eq 3 -and ($catalog | Where-Object Id -eq $new).validationStatus -eq 'bootstrap_checks_configured') 'Project list lost bootstrap status or registrations.'
    Assert ((Api "/dag-runs/list-projects/$list/artifacts").items.name -contains 'registered-projects.json') 'Project listing artifact is missing.'
    'Dagu project create, lost-response retry, existing checkout registration, import, configuration, live selector refresh, guards and listing passed.'
    $passed=$true
} finally {
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    if (!$passed -and $env:FACTORY_KEEP_FIXTURE -eq '1') {
        Write-Host "Fixture retained at $fixture"
    } else {
        $full=[IO.Path]::GetFullPath($fixture)
        $temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if ($full.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $full) -match '^factory-projects-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $full -Recurse -Force
        }
    }
}
