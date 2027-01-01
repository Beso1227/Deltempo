<#
.SYNOPSIS
    Drive the running Deltempo live-preview host over loopback TCP.
.DESCRIPTION
    Talks to the persistent --live-preview instance (LivePreviewHost): sends one
    command line, prints the one-line reply. Each render refreshes preview.png and
    preview.json in the output directory — no desktop screenshot, no relaunch,
    no rebuild between edits (rebuild/restart the preview host itself only when
    the preview code changed).

    The host listens on 127.0.0.1 (first free port from 47831) and requires the
    per-launch token from preview.ready in the output directory as the first line
    of each connection. A named pipe cannot be used: its default ACL denies the
    non-elevated client when the server is elevated, and .NET has no PipeSecurity
    constructor to fix that.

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

$ErrorActionPreference = "Stop"

# Defaults resolved in the body: $PSScriptRoot is empty in a param default when run via -File.
if (-not $Out) { $Out = Join-Path $env:TEMP "deltempo-preview" }
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot "..\src\Deltempo.App.Wpf\bin\Release\net11.0-windows\Deltempo.exe" }

function Get-PreviewEndpoint {
    $ready = Join-Path $Out "preview.ready"
    if (-not (Test-Path $ready)) { return $null }
    $text = Get-Content $ready -Raw
    $portMatch = [regex]::Match($text, "port=(\d+)")
    $tokenMatch = [regex]::Match($text, "token=([0-9a-fA-F]+)")
    if (-not $portMatch.Success -or -not $tokenMatch.Success) { return $null }
    return @{ Port = [int]$portMatch.Groups[1].Value; Token = $tokenMatch.Groups[1].Value }
}

function Send-PreviewCommand([string]$Line, [int]$TimeoutMs = 15000) {
    $endpoint = Get-PreviewEndpoint
    if (-not $endpoint) { throw "no preview.ready with port/token in $Out" }
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $client.Connect("127.0.0.1", $endpoint.Port)
        $client.ReceiveTimeout = $TimeoutMs
        $stream = $client.GetStream()
        $writer = New-Object System.IO.StreamWriter($stream)
        $writer.AutoFlush = $true
        $reader = New-Object System.IO.StreamReader($stream)
        $writer.WriteLine($endpoint.Token)
        $writer.WriteLine($Line)
        return $reader.ReadLine()
    }
    finally {
        $client.Dispose()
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
    throw "No live-preview host answering (see $Out\preview.ready). Start one with: .\scripts\live_preview.ps1 -Launch"
}

Write-Host $reply
if ($reply -like "err *") { exit 1 }
