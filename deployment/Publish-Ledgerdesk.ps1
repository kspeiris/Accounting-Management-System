[CmdletBinding()]
param([switch] $SelfContained)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$web = Join-Path $root 'src/AccountingSystem.Web'
$desktop = Join-Path $root 'src/AccountingSystem.Desktop'
$output = Join-Path $root 'dist/Ledgerdesk-Desktop'
Push-Location $web
try {
    npm.cmd ci --no-audit
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally { Pop-Location }
$standalone = if ($SelfContained) { 'true' } else { 'false' }
dotnet publish $desktop --configuration Release --runtime win-x64 --self-contained $standalone --output $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "Published Ledgerdesk to $output"
