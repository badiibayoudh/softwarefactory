$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factory = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
$fixture = Join-Path $root 'tests/gateway-capabilities-fixture.mjs'
$stdout = [System.IO.Path]::GetTempFileName()
$stderr = [System.IO.Path]::GetTempFileName()
$originalUrl = $env:FACTORY_GATEWAY_URL
$originalToken = $env:FACTORY_GATEWAY_TOKEN
$server = $null
try {
    $server = Start-Process -FilePath 'node.exe' -ArgumentList ('"' + $fixture + '"') -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    $port = $null
    for ($i = 0; $i -lt 40; $i++) {
        $log = Get-Content -LiteralPath $stdout -Raw -ErrorAction SilentlyContinue
        if ($log -match '^([0-9]+)\s*$') { $port = $Matches[1]; break }
        if ($server.HasExited) { throw 'The capability fixture exited early.' }
        Start-Sleep -Milliseconds 100
    }
    if (!$port) { throw 'The capability fixture did not start.' }
    $env:FACTORY_GATEWAY_URL = "http://127.0.0.1:$port/v1"
    $cases = @(
        @{Token='fixture-interactive'; Code='interactive_only'; Exit=20; State='connected'; Requests=$true; Ready=$false},
        @{Token='fixture-interactive'; Flag='--interactive'; Code='interactive_ready'; Exit=0; State='connected'; Requests=$true; Ready=$false},
        @{Token='fixture-live'; Flag='--interactive'; Code='interactive_unsupported'; Exit=20; State='verified'; Requests=$true; Ready=$true},
        @{Token='fixture-unverified'; Code='backend_not_verified'; Exit=20; State='unverified'; Ready=$false},
        @{Token='fixture-other'; Code='credential_unverified'; Exit=20; State='unverified'; Ready=$false},
        @{Token='fixture-live'; Code='programmatic_ready'; Exit=0; State='verified'; Requests=$true; Ready=$true}
    )
    foreach ($case in $cases) {
        $env:FACTORY_GATEWAY_TOKEN = $case.Token
        $arguments = @('gateway','check')
        if ($case.Flag) { $arguments += $case.Flag }
        $result = dotnet $factory @arguments | ConvertFrom-Json
        if ($LASTEXITCODE -ne $case.Exit -or $result.gateway.code -ne $case.Code -or !$result.gateway.connected -or
            $result.gateway.programmaticRequestReady -ne [bool]$case.Requests -or
            $result.gateway.unattendedExecutionReady -ne $case.Ready -or $result.gateway.transport.availability.state -ne $case.State) {
            throw "Unexpected readiness for the $($case.Code) fixture."
        }
    }
    'Capability contract passed for explicit interactive checks, unattended checks, authentication, and an unfamiliar adapter ID. All responses were simulated.'
} finally {
    $env:FACTORY_GATEWAY_URL = $originalUrl
    $env:FACTORY_GATEWAY_TOKEN = $originalToken
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    Remove-Item -LiteralPath $stdout,$stderr
}
