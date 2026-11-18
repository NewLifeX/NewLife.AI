# Run the Playwright E2E suite with automatic environment preparation.
# - Enables local password login and seeds the E2E account before tests
# - Restores the original AllowLogin setting afterwards (even on failure)
# Usage: pwsh -File e2e/run.ps1 [playwright args]
# Requires: dotnet build NewLife.ChatAI\NewLife.ChatAI.csproj -c Release

param([Parameter(ValueFromRemainingArguments = $true)][String[]]$PlaywrightArgs)

$ErrorActionPreference = "Stop"
$web = (Resolve-Path "$PSScriptRoot\..").Path

$code = 1
try {
    & pwsh -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\seed-user.ps1" -EnableLocalLogin

    Push-Location $web
    try {
        & npx playwright test @PlaywrightArgs
        $code = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}
finally {
    & pwsh -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\seed-user.ps1" -Restore
}

exit $code
