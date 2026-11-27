$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$dagu = Join-Path $env:LOCALAPPDATA 'software-factory/tools/dagu-2.27.0/dagu.exe'
$daguHome = Join-Path $env:LOCALAPPDATA 'software-factory/dagu'
$runId = 'plan-acceptance-' + [Guid]::NewGuid().ToString('N')
$folder = Join-Path ([System.IO.Path]::GetTempPath()) $runId
[void](New-Item -ItemType Directory -Path $folder)
$plan = Join-Path $folder 'plan.json'
$profile = Join-Path $folder 'project.json'
$previousPlan = $env:FACTORY_PLAN_PATH
$previousProfile = $env:FACTORY_PROJECT_PROFILE
$previousDigest = $env:APPROVED_PLAN_SHA256
$previousValidated = $env:VALIDATED_PLAN_SHA256
$env:FACTORY_PLAN_PATH = $plan
$env:FACTORY_PROJECT_PROFILE = $profile
$config = Join-Path $root 'config/dagu.yaml'
$base = 'a' * 40
$project = [ordered]@{ schemaVersion = 1; repository = 'owner/example'; baseCommit = $base; validationProfile = 'nodejs'; resourceClasses = @('local-build') }
$item = [ordered]@{ key='first'; title='Add an acceptance test'; scope=@('test'); acceptanceCriteria=@('One passing test'); dependencies=@(); validationProfile='nodejs'; resourceClasses=@('local-build'); risk='low' }
$second = [ordered]@{}
foreach ($key in $item.Keys) { $second[$key] = $item[$key] }
$second.key = 'second'
$second.dependencies = @('first')
$body = [ordered]@{ schemaVersion=1; planId='test-plan'; repository=$project.repository; baseCommit=$base; objective='Verify the acceptance flow'; items=@($second,$item) }

function Write-Plan {
    $body | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $plan -Encoding utf8
}
function Assert-Plan([string] $Subcommand, [int] $Exit, [string] $Code) {
    $result = dotnet $factory plan $Subcommand | ConvertFrom-Json
    if ($LASTEXITCODE -ne $Exit -or $result.code -ne $Code) { throw "Expected $Code from $Subcommand." }
    return $result
}

try {
    $project | ConvertTo-Json | Set-Content -LiteralPath $profile -Encoding utf8
    Write-Plan
    $valid = Assert-Plan validate 0 valid_plan
    if (($valid.plan.executionOrder -join ',') -ne 'first,second') { throw 'Dependencies were not ordered.' }
    $env:APPROVED_PLAN_SHA256 = $valid.plan.sha256
    $env:VALIDATED_PLAN_SHA256 = $valid.plan.sha256
    $null = Assert-Plan verify-approval 0 approved_revision_verified
    Add-Content -LiteralPath $plan -Value ' '
    $null = Assert-Plan verify-approval 22 approval_mismatch
    $changed = Assert-Plan validate 0 valid_plan
    $env:APPROVED_PLAN_SHA256 = $changed.plan.sha256
    $null = Assert-Plan verify-approval 22 approval_mismatch
    $item.dependencies = @('second')
    Write-Plan
    $null = Assert-Plan validate 22 dependency_cycle
    $item.dependencies = @('missing')
    Write-Plan
    $null = Assert-Plan validate 22 unknown_dependency
    $item.dependencies = @()
    $item.resourceClasses = @('emulator')
    Write-Plan
    $null = Assert-Plan validate 22 policy_mismatch
    $item.resourceClasses = @('local-build')
    $body.repository = 'foreign/repository'
    Write-Plan
    $null = Assert-Plan validate 22 project_mismatch
    $body.repository = $project.repository
    Write-Plan
    $original = Get-Content -LiteralPath $plan -Raw
    $original.Replace('"schemaVersion": 1','"schemaVersion": 1, "schemaVersion": 1') | Set-Content -LiteralPath $plan -Encoding utf8
    $null = Assert-Plan validate 22 invalid_artifact
    Write-Plan
    $env:FACTORY_CLI_DLL = $factory
    $env:DAGU_ENV_PASSTHROUGH = 'FACTORY_CLI_DLL,FACTORY_PLAN_PATH,FACTORY_PROJECT_PROFILE'
    $workflow = Join-Path $root 'workflows/validate-plan.yaml'
    & $dagu validate --dagu-home $daguHome --config $config $workflow
    if ($LASTEXITCODE -ne 0) { throw 'Dagu rejected the plan workflow.' }
    $start = (& $dagu start --dagu-home $daguHome --config $config --run-id $runId $workflow | Out-String)
    $status = (& $dagu status --dagu-home $daguHome --config $config --run-id $runId 'validate-plan' | Out-String)
    if (($start+$status) -notmatch 'Result: Waiting' -or $start -notmatch '(?m)check_revision\s*$') { throw 'The Dagu run did not pause before the approval-dependent step.' }
    'Plan validation and three-way revision checks passed. Dagu paused at the real approval step.'
} finally {
    & $dagu stop --dagu-home $daguHome --config $config --run-id $runId 'validate-plan'
    $env:FACTORY_PLAN_PATH = $previousPlan
    $env:FACTORY_PROJECT_PROFILE = $previousProfile
    $env:APPROVED_PLAN_SHA256 = $previousDigest
    $env:VALIDATED_PLAN_SHA256 = $previousValidated
    if (Test-Path -LiteralPath $plan) { Remove-Item -LiteralPath $plan }
    if (Test-Path -LiteralPath $profile) { Remove-Item -LiteralPath $profile }
    Remove-Item -LiteralPath $folder
}



