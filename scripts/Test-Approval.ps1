$ErrorActionPreference = 'Stop'
$repo=Split-Path -Parent $PSScriptRoot
$dagu=Join-Path $env:LOCALAPPDATA 'software-factory/tools/dagu-2.27.0/dagu.exe'
$factory=Join-Path $repo 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$state=Join-Path ([System.IO.Path]::GetTempPath()) ('factory-approval-'+[Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $state)
$profile=Join-Path $state 'project.json'
$plan=Join-Path $state 'plan.json'
Copy-Item -LiteralPath (Join-Path $repo 'templates/project-profile.example.json') -Destination $profile
$template=Get-Content -LiteralPath (Join-Path $repo 'templates/plan.example.json') -Raw
Set-Content -LiteralPath $plan -Value $template -Encoding utf8
$probe=[System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback,0)
$probe.Start()
$port=$probe.LocalEndpoint.Port
$probe.Stop()
$password=[Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$isolated=@{
    DAGU_HOME=$state; DAGU_HOST='127.0.0.1'; DAGU_PORT=[string]$port; DAGU_AUTH_MODE='builtin'; DAGU_COORDINATOR_ENABLED='false'
    DAGU_AUTH_BUILTIN_INITIAL_ADMIN_USERNAME='fixture-admin'; DAGU_AUTH_BUILTIN_INITIAL_ADMIN_PASSWORD=$password
    DAGU_DAGS_DIR=(Join-Path $repo 'workflows')
    DAGU_ENV_PASSTHROUGH='FACTORY_CLI_DLL,FACTORY_PLAN_PATH,FACTORY_PROJECT_PROFILE'
    FACTORY_CLI_DLL=$factory; FACTORY_PLAN_PATH=$plan; FACTORY_PROJECT_PROFILE=$profile
}
$config=Join-Path $repo 'config/dagu.yaml'
$server=$null
$endpoint="http://127.0.0.1:$port/api/v1"

function Wait-Status([string] $RunId, [string] $Expected) {
    for ($i=0; $i -lt 75; $i++) {
        $status=& $dagu status --dagu-home $state --config $config --run-id $RunId 'validate-plan' 2>$null | Out-String
        if ($status -match ('(?i)(Result:\s*|^)' + $Expected + '\b')) { return }
        Start-Sleep -Milliseconds 160
    }
    throw "Approval fixture did not reach $Expected."
}

try {
    $server=Start-Process -FilePath $dagu -ArgumentList @('start-all','--config',('"' + $config + '"')) `
        -Environment $isolated -WindowStyle Hidden -RedirectStandardOutput (Join-Path $state 'server.out') -RedirectStandardError (Join-Path $state 'server.err') -PassThru
    $ready=$false
    for($i=0;$i -lt 40;$i++) {
        if ($server.HasExited) { throw 'The approval fixture server exited early.' }
        try {
            $response=Invoke-WebRequest -Uri "$endpoint/dags" -SkipHttpErrorCheck -TimeoutSec 1
            if ($response.StatusCode -eq 401) {$ready=$true;break}
        } catch { }
        Start-Sleep -Milliseconds 100
    }
    if (!$ready) { throw 'Dagu did not expose an authenticated local API.' }
    $loggedIn=Invoke-RestMethod -Uri "$endpoint/auth/login" -Method Post -ContentType 'application/json' -TimeoutSec 2 `
        -Body (@{username='fixture-admin';password=$password}|ConvertTo-Json -Compress)
    $header=@{Authorization='Bearer '+$loggedIn.token}
    foreach($scenario in 'approve','reject','edited') {
        Set-Content -LiteralPath $plan -Value $template -Encoding utf8
        $started=Invoke-RestMethod -Uri "$endpoint/dags/validate-plan/start" -Headers $header -Method Post -ContentType 'application/json' -Body '{}' -TimeoutSec 5
        $run=$started.dagRunId
        if (!$run) { throw 'Dagu did not return an approval fixture run ID.' }
        Wait-Status $run 'Waiting'
        $step="$endpoint/dag-runs/validate-plan/$run/steps/validate"
        if ($scenario -eq 'reject') {
            $null=Invoke-RestMethod -Uri "$step/reject" -Method Post -Headers $header -ContentType 'application/json' -Body '{"reason":"synthetic rejection"}' -TimeoutSec 5
            Wait-Status $run 'Rejected'
            continue
        }
        if ($scenario -eq 'edited') { Add-Content -LiteralPath $plan -Value ' ' }
        $digest=(Get-FileHash -LiteralPath $plan -Algorithm SHA256).Hash.ToLowerInvariant()
        $null=Invoke-RestMethod -Uri "$step/approve" -Method Post -Headers $header -ContentType 'application/json' `
            -Body (@{inputs=@{APPROVED_PLAN_SHA256=$digest}}|ConvertTo-Json -Compress) -TimeoutSec 5
        if ($scenario -eq 'approve') { Wait-Status $run 'Succeeded' } else { Wait-Status $run 'Failed' }
    }
    'Authenticated Dagu approval, rejection and edited revision checks passed.'
} finally {
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    $full=[System.IO.Path]::GetFullPath($state)
    $temp=[System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
    if ($full.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $full) -match '^factory-approval-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}
