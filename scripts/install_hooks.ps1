<#
.SYNOPSIS
    One-time per-clone setup for the local git hooks in .githooks/.
.DESCRIPTION
    Points git at the tracked hooks (pre-commit: whitespace, secret-pattern,
    format, gitignore hygiene, build, NuGet vulnerability audit, DevSkim;
    pre-push: full test suite + analyzer blocking set) and restores the
    pinned local tools (DevSkim, version in dotnet-tools.json - the same
    version the DevSkim GitHub Action runs). VS Code commits/pushes run the
    hooks automatically once core.hooksPath is set.
    Run once per clone:
        pwsh -ExecutionPolicy Bypass -File scripts/install_hooks.ps1
#>
$ErrorActionPreference = "Stop"
Set-Location "$PSScriptRoot\.."

git config core.hooksPath .githooks
Write-Host "core.hooksPath -> .githooks"

dotnet tool restore
Write-Host "Local tools restored (DevSkim pinned in dotnet-tools.json)."

$version = (dotnet devskim version 2>&1 | Select-Object -First 1)
Write-Host "DevSkim: $version"
Write-Host "Hooks active. Bypass only for genuine emergencies: git commit/push --no-verify (say so in the PR description)."
