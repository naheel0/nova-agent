# End-to-end checks for NOVA.Agent. Run from the repo root:
#   powershell -ExecutionPolicy Bypass -File .\scripts\verify.ps1
$ErrorActionPreference = "Continue"   # dotnet writes errors to stderr; we assert on output instead
$root = Split-Path $PSScriptRoot -Parent
$proj = "$root/src/NOVA.Agent"
$pass = 0; $fail = 0

function Check($name, $condition, $detail = "") {
    if ($condition) { Write-Host "  PASS  $name" -ForegroundColor Green; $script:pass++ }
    else { Write-Host "  FAIL  $name $detail" -ForegroundColor Red; $script:fail++ }
}

function Run-Agent($prompt) {
    $out = & dotnet run --project $proj --no-build -- $prompt 2>&1 | Out-String
    if (-not $out.Trim()) { throw "agent produced no output" }
    return $out
}

Write-Host "`nBuild" -ForegroundColor Cyan
& dotnet build $proj -v q --nologo | Out-Null
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Check "project builds" $true

Write-Host "`n1. Consent gate OFF - telemetry must not initialise" -ForegroundColor Cyan
$env:NOVA_TELEMETRY_CONSENT = "0"; $env:NOVA_LOCAL_ONLY = "0"
$out = Run-Agent "What is 2+2?"
Check "sentry stays off without consent" ($out -match "sentry\s*:\s*off")
Check "agent still answers" ($out -match "NOVA:")

Write-Host "`n2. Local-only mode - must override consent" -ForegroundColor Cyan
$env:NOVA_TELEMETRY_CONSENT = "1"; $env:NOVA_LOCAL_ONLY = "1"
$out = Run-Agent "What is 2+2?"
Check "sentry off in local-only mode" ($out -match "sentry\s*:\s*off")
Check "reason is local-only" ($out -match "local-only mode")

Write-Host "`n3. Consent ON - trace must be sent with spans" -ForegroundColor Cyan
$env:NOVA_LOCAL_ONLY = "0"; $env:NOVA_TELEMETRY_CONSENT = "1"; $env:NOVA_SENTRY_DEBUG = "1"
$out = Run-Agent "What is (17*23)+5, and what time is it right now?"
$env:NOVA_SENTRY_DEBUG = $null
Check "sentry initialised" ($out -match "sentry\s*:\s*on")
Check "transaction actually transmitted" ($out -match "successfully sent")
Check "invoke_agent transaction present" ($out -match '"transaction":"gen_ai\.invoke_agent"')
Check "model call span present" ($out -match '"op":"gen_ai\.chat"')
Check "tool call span present" ($out -match '"op":"gen_ai\.execute_tool"')
Check "token usage on spans" ($out -match '"gen_ai\.usage\.input_tokens":\d+')

Write-Host "`n4. Prompt content must NOT be in traces by default" -ForegroundColor Cyan
$env:NOVA_SENTRY_DEBUG = "1"
$out = Run-Agent "What is (17*23)+5, and what time is it right now?"
$env:NOVA_SENTRY_DEBUG = $null
Check "no message bodies in payload" (-not ($out -match 'gen_ai\.request\.messages'))
Check "no raw prompt text in payload" (-not ($out -match 'what time is it right now'))

Write-Host "`n5. Calculator recovers instead of throwing" -ForegroundColor Cyan
$env:NOVA_SENTRY_DEBUG = "1"
$out = Run-Agent "What is the square root of 2 to 4 decimal places?"
$env:NOVA_SENTRY_DEBUG = $null
$toolFails = ([regex]::Matches($out, '"op":"gen_ai\.execute_tool","description":"execute_tool calculate","status":"internal_error"')).Count
Check "no failed calculate spans" ($toolFails -eq 0) "(found $toolFails)"
Check "answer is 1.4142" ($out -match "1\.4142")

Write-Host "`n6. SQLite persistence" -ForegroundColor Cyan
$db = Join-Path $env:LOCALAPPDATA "NOVA/nova.db"
Check "database exists" (Test-Path $db)
$notes = (& dotnet run --project $proj --no-build -- "Search my notes for PR" 2>&1 | Out-String)
Check "notes are queryable through a tool" ($notes -match "notes")

Write-Host "`n----------------------------------------"
if ($fail -eq 0) { Write-Host "ALL CHECKS PASSED ($pass)" -ForegroundColor Green }
else { Write-Host "$pass passed, $fail FAILED" -ForegroundColor Red; exit 1 }
