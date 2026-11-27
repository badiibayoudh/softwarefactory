param(
    [ValidateSet('server', 'validate', 'start', 'dry')]
    [string] $Action = 'server',
    [ValidateSet('factory-smoke', 'validate-plan', 'interactive-ide', 'goal-intake', 'goal-reconcile')]
    [string] $Workflow = 'factory-smoke'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$factoryHome = Join-Path $env:LOCALAPPDATA 'software-factory'
$dagu = Join-Path $factoryHome 'tools/dagu-2.27.0/dagu.exe'
$daguHome = Join-Path $factoryHome 'dagu'
$env:DAGU_HOME = $daguHome
$env:DAGU_HOST = '127.0.0.1'
$env:DAGU_PORT = '18791'
$env:DAGU_AUTH_MODE = 'builtin'
$env:DAGU_COORDINATOR_ENABLED = 'false'
$source = Join-Path $root 'workflows'
$env:FACTORY_DAGU_HOME = $daguHome
$env:FACTORY_DAGU_CONFIG = Join-Path $root 'config/dagu.yaml'
$env:FACTORY_DAGU_WORKFLOWS = Join-Path $daguHome 'factory-workflows'
$env:DAGU_DAGS_DIR = $env:FACTORY_DAGU_WORKFLOWS
$env:DAGU_ENV_PASSTHROUGH = 'FACTORY_CLI_DLL,FACTORY_GATEWAY_URL,FACTORY_PLAN_PATH,FACTORY_PROJECT_PROFILE,FACTORY_REPOSITORY_PATH,FACTORY_ISSUE_NUMBER,FACTORY_VSCODE_EXE,FACTORY_DAGU_HOME,FACTORY_DAGU_CONFIG,FACTORY_DAGU_WORKFLOWS'
$env:FACTORY_CLI_DLL = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
if (!(Test-Path -LiteralPath $env:FACTORY_CLI_DLL -PathType Leaf)) {
    throw 'Build the Factory CLI in Release configuration before starting Dagu.'
}
if (!(Test-Path -LiteralPath $dagu -PathType Leaf)) {
    throw 'The pinned Dagu executable is missing from the local tools folder.'
}
$config = $env:FACTORY_DAGU_CONFIG
$projectJson = & dotnet $env:FACTORY_CLI_DLL project list
if ($LASTEXITCODE -ne 0) { throw 'Unable to load the Factory project registry.' }
$projectList = @($projectJson | ConvertFrom-Json)
$ids = @($projectList | ForEach-Object { $_.id })
if ($ids.Count -eq 0) { $ids = @('unregistered') }
$enum = ConvertTo-Json -InputObject $ids -Compress
[void][IO.Directory]::CreateDirectory($env:DAGU_DAGS_DIR)
foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.yaml' -File) {
    $yaml = [IO.File]::ReadAllText($file.FullName)
    if ($file.Name -eq 'goal-intake.yaml') {
        $yaml = $yaml.Replace('enum: [unregistered] # FACTORY_PROJECT_SELECTOR', "enum: $enum # FACTORY_PROJECT_SELECTOR")
    }
    $destination = Join-Path $env:DAGU_DAGS_DIR $file.Name
    if (!(Test-Path -LiteralPath $destination) -or [IO.File]::ReadAllText($destination) -ne $yaml) {
        $temp = $destination + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
        [IO.File]::WriteAllText($temp, $yaml)
        [IO.File]::Move($temp, $destination, $true)
    }
}
if ($Action -eq 'server') {
    & $dagu start-all --config $config --host '127.0.0.1' --port 18791
} else {
    & $dagu $Action --config $config (Join-Path $env:DAGU_DAGS_DIR "$Workflow.yaml")
}
exit $LASTEXITCODE



