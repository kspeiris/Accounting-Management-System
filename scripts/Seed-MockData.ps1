[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)] [int] $Port = 5187,
    [string] $ApiUrl
)

$ErrorActionPreference = 'Stop'

if (-not $ApiUrl) {
    $ApiUrl = "http://127.0.0.1:$Port"
}

$env:LEDGERDESK_URL = $ApiUrl
$scriptPath = Join-Path $PSScriptRoot 'seed-mock-data.mjs'

Write-Host "Running mock data seeder against $ApiUrl..." -ForegroundColor Cyan
node $scriptPath
if ($LASTEXITCODE -ne 0) {
    throw "Mock data seeding failed with exit code $LASTEXITCODE."
}
