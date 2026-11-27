param(
    [Parameter(Mandatory)]
    [string] $GatewayRoot
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$server = Join-Path (Resolve-Path -LiteralPath $GatewayRoot).Path 'server.mjs'
if (!(Test-Path -LiteralPath $server -PathType Leaf)) { throw 'The Gateway checkout is missing server.mjs.' }
$state = Join-Path ([System.IO.Path]::GetTempPath()) ('factory-smoke-' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $state)
$stdout = Join-Path $state 'gateway.out'
$stderr = Join-Path $state 'gateway.err'
$gateway = $null
Push-Location -LiteralPath $root
try {
    dotnet build src/Factory.Cli -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'The Factory CLI build failed.' }
    & (Join-Path $PSScriptRoot 'Start-Dagu.ps1') -Action validate
    if ($LASTEXITCODE -ne 0) { throw 'Dagu rejected the smoke workflow.' }

    $isolated = @{
        PORT = '0'
        CHATGPT_GATEWAY_TRANSPORT = 'mock'
        CHATGPT_GATEWAY_MONITOR_PERSIST = 'false'
        CHATGPT_GATEWAY_API_KEY = 'mock-admin-no-upstream-access-0123'
        CHATGPT_GATEWAY_CLIENTS = '[{"token":"mock-worker-no-upstream-access-0123","clientId":"probe","sessionId":"probe","factoryRunId":"probe","role":"developer"}]'
    }
    $gateway = Start-Process -FilePath 'node.exe' -ArgumentList 'server.mjs' -WorkingDirectory (Split-Path -Parent $server) `
        -Environment $isolated -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    $endpoint = $null
    for ($i = 0; $i -lt 60; $i++) {
        $log = Get-Content -LiteralPath $stdout -Raw -ErrorAction SilentlyContinue
        if ($log -match 'HTTP API:\s+http://localhost:(\d+)') { $endpoint = 'http://127.0.0.1:' + $Matches[1] + '/v1'; break }
        if ($gateway.HasExited) { throw 'The isolated Gateway exited before binding.' }
        Start-Sleep -Milliseconds 100
    }
    if (!$endpoint) { throw 'The isolated Gateway did not start.' }
    $originalUrl = $env:FACTORY_GATEWAY_URL
    $originalToken = $env:FACTORY_GATEWAY_TOKEN
    try {
        $env:FACTORY_GATEWAY_URL = $endpoint
        $env:FACTORY_GATEWAY_TOKEN = 'mock-worker-no-upstream-access-0123'
        & (Join-Path $PSScriptRoot 'Start-Dagu.ps1') -Action start
        if ($LASTEXITCODE -ne 0) { throw 'The Dagu smoke run failed.' }
        $factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
        $env:FACTORY_GATEWAY_TOKEN = 'mock-worker-no-upstream-access-0123'
        $mock = dotnet $factory gateway check | ConvertFrom-Json
        if ($LASTEXITCODE -ne 20 -or $mock.gateway.code -ne 'simulation_only' -or $mock.gateway.programmaticExecutionReady -or
            !$mock.gateway.authentication.ready -or !$mock.gateway.clients.multiClient -or !$mock.gateway.clients.scopedAvailable -or
            $mock.gateway.transport.availability.state -ne 'simulated') { throw 'The CLI accepted a mock for live execution or misreported auth.' }
        $env:FACTORY_GATEWAY_TOKEN = 'mock-wrong-credential-0000'
        $mock = dotnet $factory gateway check --allow-test-backend | ConvertFrom-Json
        if ($LASTEXITCODE -ne 20 -or $mock.gateway.authentication.ready -or $mock.gateway.programmaticExecutionReady -or
            $mock.gateway.code -ne 'credential_unverified') { throw 'The simulation opt-in reported an unverified credential or live readiness.' }
        'Backend capabilities and the authenticated live-readiness gate passed.'
        $env:FACTORY_GATEWAY_URL = 'https://example.invalid/v1'
        $check = dotnet $factory gateway check | ConvertFrom-Json
        if ($LASTEXITCODE -ne 20 -or $check.gateway.code -ne 'loopback_v1_required') { throw 'The CLI accepted a non-loopback URL.' }
        'Gateway URL guard passed.'
    } finally {
        $env:FACTORY_GATEWAY_URL = $originalUrl
        $env:FACTORY_GATEWAY_TOKEN = $originalToken
    }
} finally {
    if ($gateway -and !$gateway.HasExited) {
        Stop-Process -Id $gateway.Id
        $gateway.WaitForExit()
    }
    if (Test-Path -LiteralPath $stdout) { Remove-Item -LiteralPath $stdout }
    if (Test-Path -LiteralPath $stderr) { Remove-Item -LiteralPath $stderr }
    Remove-Item -LiteralPath $state
    Pop-Location
}
