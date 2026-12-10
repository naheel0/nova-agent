# Runs a small batch of prompts so the Sentry AI Agents dashboards have data.
# Usage:  ./demo.ps1 cloud     or     ./demo.ps1 ollama
param([string]$Provider = "cloud")

$ErrorActionPreference = "Stop"
$env:NOVA_PROVIDER = $Provider
$root = Split-Path $PSScriptRoot -Parent

$prompts = @(
    "What is (17*23)+5, and what time is it right now?",
    "Save a note that says 'review PR 42 tomorrow'.",
    "Search my notes for PR.",
    "What is the square root of 2 to 4 decimal places?",
    "Add up 128, 99 and 47, then tell me the current time."
)

foreach ($p in $prompts) {
    Write-Host ""
    Write-Host ("=" * 72) -ForegroundColor DarkGray
    Write-Host "PROMPT: $p" -ForegroundColor Cyan
    dotnet run --project "$root/src/NOVA.Agent" --no-build -- $p
}

Write-Host ""
Write-Host "Done. Open https://sentry.io -> Explore -> Traces" -ForegroundColor Green
