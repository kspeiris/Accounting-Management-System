[CmdletBinding()]
param(
    [switch] $NoBuild,
    [switch] $Web,
    [switch] $NoBrowser,
    [switch] $Seed,
    [ValidateRange(1024, 65535)] [int] $Port = 5187,
    [string] $DataDirectory,
    [string] $Restore
)

$ErrorActionPreference = 'Stop'
$webPath = Join-Path $PSScriptRoot 'src/AccountingSystem.Web'
$apiPath = Join-Path $PSScriptRoot 'src/AccountingSystem.API'
$desktopPath = Join-Path $PSScriptRoot 'src/AccountingSystem.Desktop'

if ($DataDirectory) { $env:LEDGERDESK_DATA = [IO.Path]::GetFullPath($DataDirectory) }
$env:LEDGERDESK_PORT = [string]$Port
$env:LEDGERDESK_OPEN_BROWSER = if ($NoBrowser -or $Restore) { 'false' } else { 'true' }
if ($Restore) { $Restore = (Resolve-Path -LiteralPath $Restore).Path }
$useApi = $Web -or $NoBrowser -or $Restore
$project = if ($useApi) { Join-Path $apiPath 'AccountingSystem.API.csproj' } else {
    Join-Path $desktopPath 'AccountingSystem.Desktop.csproj'
}

if (-not $NoBuild) {
    if (-not $Restore) {
        Push-Location $webPath
        try {
            if (-not (Test-Path -LiteralPath 'node_modules/.package-lock.json')) {
                npm.cmd ci --no-audit
                if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            }
            npm.cmd run build
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
        finally { Pop-Location }
    }
    dotnet build $project --configuration Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not $useApi) {
    $exe = Join-Path $desktopPath 'bin/Release/net10.0-windows/Ledgerdesk.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Build Ledgerdesk Desktop before using -NoBuild.' }
    $window = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -Wait -PassThru
    exit $window.ExitCode
}

$dll = Join-Path $apiPath 'bin/Release/net10.0/AccountingSystem.API.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Build Ledgerdesk before using -NoBuild.' }

if ($Seed) {
    $seedScript = Join-Path $PSScriptRoot 'scripts/Seed-MockData.ps1'
    [void][System.Threading.Tasks.Task]::Run([Action]{
        Start-Sleep -Seconds 2
        & $seedScript -Port $Port
    })
}

Push-Location $apiPath
try {
    if ($Restore) { dotnet $dll --restore $Restore }
    else { dotnet $dll }
    exit $LASTEXITCODE
}
finally { Pop-Location }
