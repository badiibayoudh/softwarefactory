param([switch] $IncludeHeadlessCline)
$ErrorActionPreference = 'Stop'
if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'These version pins and checksums are for Windows x64.'
}
$toolRoot = Join-Path $env:LOCALAPPDATA 'software-factory/tools'
[void](New-Item -ItemType Directory -Path $toolRoot -Force)

$releases = @(
    @{
        Folder='dagu-2.27.0'; Archive='dagu_2.27.0_windows_amd64.zip'; Exe='dagu.exe'; VersionArg='version'
        Url='https://github.com/dagu-org/dagu/releases/download/v2.27.0/dagu_2.27.0_windows_amd64.zip'
        Sha256='7dd374e7d42c0e008aa740517a243c4218708b708173c0302918bde7d59f9711'
    },
    @{
        Folder='gh-2.106.0'; Archive='gh_2.106.0_windows_amd64.zip'; Exe='bin/gh.exe'; VersionArg='--version'
        Url='https://github.com/cli/cli/releases/download/v2.106.0/gh_2.106.0_windows_amd64.zip'
        Sha256='d406f442ca0baa3d3e9c695e9cded1aa48e67dad3294b8947e5ab84f980b4844'
    }
)

foreach ($release in $releases) {
    $folder = Join-Path $toolRoot $release.Folder
    $exe = Join-Path $folder $release.Exe
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
        if (Test-Path -LiteralPath $folder) { throw "An incomplete tool install exists at $folder. Reconcile it before retrying." }
        $archive = Join-Path $toolRoot ([Guid]::NewGuid().ToString('N') + '-' + $release.Archive)
        try {
            Invoke-WebRequest -Uri $release.Url -OutFile $archive -TimeoutSec 60
            if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $release.Sha256) {
                throw "Checksum mismatch for $($release.Folder)."
            }
            Expand-Archive -LiteralPath $archive -DestinationPath $folder
        } finally {
            if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
        }
    }
    & $exe $release.VersionArg
    if ($LASTEXITCODE -ne 0) { throw "Version check failed for $($release.Folder)." }
}

if (!$IncludeHeadlessCline) { return }

$clineRoot = Join-Path $toolRoot 'cline-3.0.76'
$cline = Join-Path $clineRoot 'node_modules/@cline/cli-windows-x64/bin/cline.exe'
if (!(Test-Path -LiteralPath $cline -PathType Leaf)) {
    npm.cmd install --prefix $clineRoot --ignore-scripts --no-audit --no-fund '@cline/cli-windows-x64@3.0.76'
    if ($LASTEXITCODE -ne 0) { throw 'Cline install failed.' }
}
& $cline --version
if ($LASTEXITCODE -ne 0) { throw 'Cline version check failed.' }
