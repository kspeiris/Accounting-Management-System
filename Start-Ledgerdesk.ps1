[CmdletBinding()]
param(
    [switch] $NoBuild,
    [switch] $Web,
    [switch] $NoBrowser,
    [ValidateRange(1024, 65535)] [int] $Port = 5187,
    [string] $DataDirectory,
    [string] $Restore
)

$ErrorActionPreference = 'Stop'
$web = Join-Path $PSScriptRoot 'src/AccountingSystem.Web'
$api = Join-Path $PSScriptRoot 'src/AccountingSystem.API'
$desktop = Join-Path $PSScriptRoot 'src/AccountingSystem.Desktop'

if ($DataDirectory) { $env:LEDGERDESK_DATA = [IO.Path]::GetFullPath($DataDirectory) }
$env:LEDGERDESK_PORT = [string]$Port
$env:LEDGERDESK_OPEN_BROWSER = if ($NoBrowser -or $Restore) { 'false' } else { 'true' }
if ($Restore) { $Restore = (Resolve-Path -LiteralPath $Restore).Path }
$useApi = $Web -or $NoBrowser -or $Restore
$project = if ($useApi) { Join-Path $api 'AccountingSystem.API.csproj' } else {
    Join-Path $desktop 'AccountingSystem.Desktop.csproj'
}

if (-not $NoBuild) {
    if (-not $Restore) {
        Push-Location $web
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
    $exe = Join-Path $desktop 'bin/Release/net10.0-windows/Ledgerdesk.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Build Ledgerdesk Desktop before using -NoBuild.' }
    $window = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -Wait -PassThru
    exit $window.ExitCode
}

$dll = Join-Path $api 'bin/Release/net10.0/AccountingSystem.API.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Build Ledgerdesk before using -NoBuild.' }
Push-Location $api
try {
    if ($Restore) { dotnet $dll --restore $Restore }
    else { dotnet $dll }
    exit $LASTEXITCODE
}
finally { Pop-Location }
