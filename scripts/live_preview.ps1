<#
.SYNOPSIS
    Drive the running Deltempo live-preview host over its named pipe.
.DESCRIPTION
    Talks to the persistent --live-preview instance (LivePreviewHost): sends one
    command line, prints the one-line reply. Each render refreshes preview.png and
    preview.json in the output directory — no desktop screenshot, no relaunch,
    no rebuild between edits (rebuild/restart the preview host itself only when
    the preview code changed).

    Examples:
        .\scripts\live_preview.ps1 -Launch
        .\scripts\live_preview.ps1 "view=Memory size=1100x720"
        .\scripts\live_preview.ps1 "view=Cleaner modal=settings theme=light"
        .\scripts\live_preview.ps1 ping
        .\scripts\live_preview.ps1 -Quit

    Commands: ping | render | view=<Cleaner|LargeFiles|Startup|Processes|Memory|
    SystemRepair|Apps|ForceDelete> | size=WxH | theme=dark|light |
    modal=none|settings|about|celebration | show | hide | quit
    Keys combine in one line separated by spaces or ';'.
.PARAMETER Command
    The command line to send. Default: ping.
.PARAMETER Out
    Preview output directory (preview.png / preview.json / preview.ready).
.PARAMETER Exe
    Deltempo.exe used when -Launch is given.
.PARAMETER Launch
    Start the preview host first if no instance answers ping. The app manifest
    requires elevation, so this shows one UAC prompt per preview session.
.PARAMETER Quit
    Send 'quit' to stop the preview host.
#>
[CmdletBinding()]
param(
    [string]$Command = "ping",
    [string]$Out = "",
    [string]$Exe = "",
    [switch]$Launch,
    [switch]$Quit
)

# Defaults resolved in the body: $PSScriptRoot is empty in a param default when run via -File.
if (-not $Out) { $Out = Join-Path $env:TEMP "deltempo-preview" }
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot "..\src\Deltempo.App.Wpf\bin\Release\net11.0-windows\Deltempo.exe" }

$ErrorActionPreference = "Stop"
$PipeName = "deltempo-live-preview"

function Send-PreviewCommand([string]$Line, [int]$TimeoutMs = 15000) {
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream(".", $PipeName, [System.IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect($TimeoutMs)
        $writer = New-Object System.IO.StreamWriter($pipe)
        $writer.AutoFlush = $true
        $reader = New-Object System.IO.StreamReader($pipe)
        $writer.WriteLine($Line)
        return $reader.ReadLine()
    }
    finally {
        $pipe.Dispose()
    }
}

function Test-PreviewAlive {
    try { return [bool](Send-PreviewCommand "ping" 2000) }
    catch { return $false }
}

if ($Quit) { $Command = "quit" }

if ($Launch -and -not (Test-PreviewAlive)) {
    if (-not (Test-Path $Exe)) { throw "Executable not found: $Exe (build first: dotnet build deltempo.sln -c Release)" }
    New-Item -ItemType Directory -Force -Path $Out | Out-Null
    Write-Host "Launching live-preview host (approve the UAC prompt) ..."
    Start-Process -FilePath $Exe -ArgumentList @("--live-preview", $Out) | Out-Null
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline -and -not (Test-PreviewAlive)) { Start-Sleep -Milliseconds 500 }
    if (-not (Test-PreviewAlive)) { throw "Preview host did not come up within 60s." }
}

try {
    $reply = Send-PreviewCommand $Command
} catch {
    throw "No live-preview host answering on pipe '$PipeName'. Start one with: .\scripts\live_preview.ps1 -Launch"
}

Write-Host $reply
if ($reply -like "err *") { exit 1 }
