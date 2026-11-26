[CmdletBinding()]
param(
    [switch] $NoBuild,
    [switch] $NoBrowser,
    [ValidateRange(1024, 65535)] [int] $Port = 5187,
    [string] $DataDirectory,
    [string] $Restore
)

$ErrorActionPreference = 'Stop'
$web = Join-Path $PSScriptRoot 'src/AccountingSystem.Web'
$api = Join-Path $PSScriptRoot 'src/AccountingSystem.API'

if ($DataDirectory) { $env:LEDGERDESK_DATA = [IO.Path]::GetFullPath($DataDirectory) }
$env:LEDGERDESK_PORT = [string]$Port
$env:LEDGERDESK_OPEN_BROWSER = if ($NoBrowser -or $Restore) { 'false' } else { 'true' }
if ($Restore) { $Restore = (Resolve-Path -LiteralPath $Restore).Path }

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
    dotnet build (Join-Path $api 'AccountingSystem.API.csproj') --configuration Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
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
