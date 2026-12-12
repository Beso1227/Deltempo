# ==============================================================================
# Deltempo Standalone Executable Release Builder
# ==============================================================================
# Builds self-contained single-file GUI + CLI binaries for win-x64 (primary) and
# win-arm64, then optionally packages and signs MSIX bundles.
#
#   .\scripts\build_release_exe.ps1
#   .\scripts\build_release_exe.ps1 -SignCertPath .\cert.pfx -SignCertPassword pw
#
# FIXED DESTINATION: dist\ is the only place final artifacts ever land -
# Deltempo.exe, deltempo_cli.exe, Deltempo-arm64.exe, deltempo_cli-arm64.exe,
# the MSIX packages, checksums.sha256 and integrity.json. Publish staging
# happens in dist\.stage-* subfolders and is removed when the build finishes.
# Legacy duplicate locations (repo-root exes, publish\, publish_cli\,
# publish_arm64\, publish_cli_arm64\) are deleted at the start of every run
# so there is always exactly one copy of what was built. The release
# workflow (.github/workflows/release.yml) already consumes dist\ only.
# ==============================================================================

[CmdletBinding()]
param(
    # Optional Authenticode signing material, forwarded to scripts\build_msix.ps1.
    # Omit both to leave the MSIX unsigned (the portable exe is still produced).
    [string]$SignCertPath,
    [string]$SignCertPassword
)

$ErrorActionPreference = "Stop"

$projectRoot = "$PSScriptRoot\.."
Set-Location $projectRoot

Write-Host ">>> Building and Publishing Standalone Deltempo (GUI and CLI: win-x64 + win-arm64)..." -ForegroundColor Cyan

# Terminate any running instances if possible
Get-Process "deltempo_cli", "Deltempo" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

function Patch-DirectWriteForwarderEntry([string]$ExePath) {
    # .NET 11 moved DirectWriteForwarder.dll from native/ to lib/ in the
    # WindowsDesktop runtime pack, so the single-file bundler records it as
    # a managed assembly (bundle entry type 1). The file is mixed-mode
    # (CLR header present, no exports), so the host's managed load from the
    # bundle dies with BadImageFormatException in WPF ApplicationInit and
    # the GUI never opens - while the identical bytes load fine loose
    # (multi-file publish, framework-dependent build). Flip the entry type
    # to NativeBinary (2), the value every real native lib carries
    # (wpfgfx_cor3.dll etc.), so the host extracts and LoadLibrary's it.
    # Entry layout in the bundle header: [type:1][pathLength:1][path bytes]
    # - the deps.json text occurrence is discriminated by the same check.
    # Asserts exactly one patched entry: if a future SDK fixes the
    # classification (or changes the format), this fails the build instead
    # of silently shipping a broken or double-patched binary.
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $bytes = [System.IO.File]::ReadAllBytes($ExePath)
    $text = $latin1.GetString($bytes)
    $needle = "DirectWriteForwarder.dll"
    $patched = 0
    $idx = 0
    while ($true) {
        $hit = $text.IndexOf($needle, $idx, [StringComparison]::Ordinal)
        if ($hit -lt 0) { break }
        if ($hit -ge 2 -and $bytes[$hit - 1] -eq 24 -and $bytes[$hit - 2] -eq 1) {
            $bytes[$hit - 2] = 2
            $patched++
        }
        $idx = $hit + 1
    }
    if ($patched -ne 1) {
        throw "DirectWriteForwarder bundle patch expected exactly 1 entry in $ExePath, found $patched - bundle format may have changed; investigate before shipping."
    }
    [System.IO.File]::WriteAllBytes($ExePath, $bytes)
    Write-Host ">>> Patched DirectWriteForwarder bundle entry to NativeBinary in $ExePath" -ForegroundColor DarkYellow
}

function Safe-CopyExecutable($src, $dst) {
    if (Test-Path $dst) {
        $oldFile = "$dst.old"
        Remove-Item -Path $oldFile -Force -ErrorAction SilentlyContinue
        try {
            Move-Item -Path $dst -Destination $oldFile -Force -ErrorAction SilentlyContinue
        } catch {}
    }
    Copy-Item -Path $src -Destination $dst -Force
    Remove-Item -Path "$dst.old" -Force -ErrorAction SilentlyContinue
}

# ---------------------------------------------------------------------------
# Single fixed destination: dist\. Everything final lands there, and only
# there. Remove legacy duplicate copies and any previous run's finals /
# staging leftovers so dist\ always mirrors exactly what this build made.
# ---------------------------------------------------------------------------
$distDir = "$projectRoot\dist"
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

foreach ($legacyDir in @("publish", "publish_cli", "publish_arm64", "publish_cli_arm64")) {
    $legacyPath = Join-Path $projectRoot $legacyDir
    if (Test-Path $legacyPath) {
        Write-Host ">>> Removing legacy duplicate build folder: $legacyDir" -ForegroundColor DarkYellow
        Remove-Item -Path $legacyPath -Recurse -Force
    }
}
foreach ($legacyExe in @("Deltempo.exe", "deltempo_cli.exe")) {
    $legacyPath = Join-Path $projectRoot $legacyExe
    if (Test-Path $legacyPath) {
        Write-Host ">>> Removing legacy duplicate copy: $legacyExe (repo root)" -ForegroundColor DarkYellow
        Remove-Item -Path $legacyPath -Force
    }
}
foreach ($stale in @("Deltempo.exe", "deltempo_cli.exe", "Deltempo-arm64.exe", "deltempo_cli-arm64.exe", "checksums.sha256", "integrity.json")) {
    Remove-Item -Path (Join-Path $distDir $stale) -Force -ErrorAction SilentlyContinue
}
Get-ChildItem -Path $distDir -Filter "Deltempo-*.msix" -File -ErrorAction SilentlyContinue | Remove-Item -Force
Get-ChildItem -Path $distDir -Directory -Filter ".stage-*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -Path $distDir -Directory -Filter "msix_stage_*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force

function Publish-App([string]$Project, [string]$Rid, [string]$StageDir, [string]$ExeName, [string]$FinalName) {
    if (Test-Path $StageDir) { Remove-Item -Path $StageDir -Recurse -Force }
    Write-Host ">>> Publishing [$Rid] $ExeName -> dist\$FinalName (staging: $StageDir)..." -ForegroundColor Cyan
    dotnet publish $Project `
        -c Release `
        -r $Rid `
        --self-contained true `
        /p:PublishSingleFile=true `
        /p:IncludeNativeLibrariesForSelfExtract=true `
        /p:EnableCompressionInSingleFile=true `
        "-p:SourceRevisionId=$sha" `
        -o $StageDir
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $ExeName ($Rid)." }
    # GUI single-file bundles need the DirectWriteForwarder entry-type patch
    # (see Patch-DirectWriteForwarderEntry); CLI bundles don't load WPF.
    if ($ExeName -eq "Deltempo.exe") { Patch-DirectWriteForwarderEntry "$StageDir\$ExeName" }
    Safe-CopyExecutable "$StageDir\$ExeName" "$distDir\$FinalName"
}

$sha = (git rev-parse HEAD).Trim()

# win-x64 is the primary/supported target; win-arm64 is built alongside it so
# Windows-on-ARM devices get a native binary instead of running the x64 one
# under emulation. Both are single-file and self-contained; neither requires
# the .NET runtime on the target machine.
$guiStageX64   = "$distDir\.stage-gui-x64"
$guiStageArm64 = "$distDir\.stage-gui-arm64"
$cliStageX64   = "$distDir\.stage-cli-x64"
$cliStageArm64 = "$distDir\.stage-cli-arm64"

# GUI binaries
Publish-App "src/Deltempo.App.Wpf/WinTempCleaner.csproj" "win-x64"   $guiStageX64   "Deltempo.exe"     "Deltempo.exe"
Publish-App "src/Deltempo.App.Wpf/WinTempCleaner.csproj" "win-arm64" $guiStageArm64 "Deltempo.exe"     "Deltempo-arm64.exe"

# CLI binaries
Publish-App "src/Deltempo.Cli/Deltempo.Cli.csproj"       "win-x64"   $cliStageX64   "deltempo_cli.exe" "deltempo_cli.exe"
Publish-App "src/Deltempo.Cli/Deltempo.Cli.csproj"       "win-arm64" $cliStageArm64 "deltempo_cli.exe" "deltempo_cli-arm64.exe"

# Verify generated executables (in the fixed destination only)
$guiItem = Get-Item "$distDir\Deltempo.exe"
$cliItem = Get-Item "$distDir\deltempo_cli.exe"

Write-Host "SUCCESS: Standalone executables updated successfully!" -ForegroundColor Green
Write-Host ("   GUI Standalone: {0} ({1:N2} MB)" -f $guiItem.FullName, ($guiItem.Length / 1MB))
Write-Host ("   CLI Standalone: {0} ({1:N2} MB)" -f $cliItem.FullName, ($cliItem.Length / 1MB))

# Compute SHA-256 for release verification and generate integrity manifests
# for the fixed destination.
$sha256 = (Get-FileHash $guiItem.FullName -Algorithm SHA256).Hash.ToLower()
Write-Host "   SHA-256 (Deltempo.exe): $sha256"
if (Test-Path "$projectRoot\scripts\generate_checksums.ps1") {
    & "$projectRoot\scripts\generate_checksums.ps1" -TargetDir $distDir
}

# Package the MSIX alongside the portable exes, staging payloads from the
# per-arch GUI staging folders (removed below once packaging is done).
# The portable single-file remains the primary artefact; the MSIX is the
# optional installable channel (Start-menu entry, auto-update via store feed).
if (Test-Path "$projectRoot\scripts\build_msix.ps1") {
    Write-Host ">>> Packaging MSIX (x64 + arm64)..." -ForegroundColor Cyan

    # Only pass signing material when it is actually supplied; otherwise
    # build_msix.ps1 deliberately leaves the package unsigned rather than failing.
    $msixParams = @{ OutputDir = $distDir }
    if ($SignCertPath) { $msixParams.SignCertPath = $SignCertPath }
    if ($SignCertPassword) { $msixParams.SignCertPassword = $SignCertPassword }

    & "$projectRoot\scripts\build_msix.ps1" -PayloadDir $guiStageX64 -Architecture x64 @msixParams
    if ($LASTEXITCODE -ne 0) { throw "MSIX packaging failed for x64." }
    & "$projectRoot\scripts\build_msix.ps1" -PayloadDir $guiStageArm64 -Architecture arm64 @msixParams
    if ($LASTEXITCODE -ne 0) { throw "MSIX packaging failed for arm64." }
}

# Staging has served its purpose: dist\ keeps final artifacts only.
foreach ($stageDir in @($guiStageX64, $guiStageArm64, $cliStageX64, $cliStageArm64)) {
    Remove-Item -Path $stageDir -Recurse -Force -ErrorAction SilentlyContinue
}
Get-ChildItem -Path $distDir -Directory -Filter "msix_stage_*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force

Write-Host ""
Write-Host "SUCCESS: All standalone binaries are freshly built in dist\ and synchronized!" -ForegroundColor Green
