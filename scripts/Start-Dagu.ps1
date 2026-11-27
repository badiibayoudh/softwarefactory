param(
    [ValidateSet('server', 'validate', 'start', 'dry')]
    [string] $Action = 'server',
    [ValidateSet('factory-smoke', 'validate-plan', 'interactive-ide')]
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
$env:DAGU_DAGS_DIR = Join-Path $root 'workflows'
$env:DAGU_ENV_PASSTHROUGH = 'FACTORY_CLI_DLL,FACTORY_GATEWAY_URL,FACTORY_PLAN_PATH,FACTORY_PROJECT_PROFILE,FACTORY_REPOSITORY_PATH,FACTORY_ISSUE_NUMBER,FACTORY_VSCODE_EXE'
$env:FACTORY_CLI_DLL = Join-Path $root 'src/Factory.Cli/bin/Release/net10.0/factory.dll'
if (!(Test-Path -LiteralPath $env:FACTORY_CLI_DLL -PathType Leaf)) {
    throw 'Build the Factory CLI in Release configuration before starting Dagu.'
}
if (!(Test-Path -LiteralPath $dagu -PathType Leaf)) {
    throw 'The pinned Dagu executable is missing from the local tools folder.'
}
$config = Join-Path $root 'config/dagu.yaml'
if ($Action -eq 'server') {
    & $dagu start-all --config $config --host '127.0.0.1' --port 18791
} else {
    & $dagu $Action --config $config (Join-Path $root ("workflows/$Workflow.yaml"))
}
exit $LASTEXITCODE



