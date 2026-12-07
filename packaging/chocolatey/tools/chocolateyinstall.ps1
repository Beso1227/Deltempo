$ErrorActionPreference = 'Stop'

# Deltempo Chocolatey install: download the official single-file executables
# from the GitHub release, verify SHA-256 (the release checksums.sha256
# values), and shim both binaries. Per release, bump $version and the four
# hashes together with deltempo.nuspec.
$version = '4.0.3'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition

if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo-arm64.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli-arm64.exe"
    $guiHash = 'DD7D8E28464B636EEBE89D7A03E5E9CF83AF3FF90CFDDC8E983A9E6EC5F5CBD3'
    $cliHash = '7051C5164AB37C8E843D9DD9F0129FF71E6119ED22D061EE638563F5FACECDD6'
}
else {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli.exe"
    $guiHash = '458F4F7900B7E258F37A1A2D99A7348C6EEE9B27817C411C7CA07B2D5DA24B7A'
    $cliHash = '7FD1C91D3355CE24FC7AFFBD4DCB55F43AFFD6A1C068EB20A649E784496E5BE6'
}

$guiPath = Join-Path $toolsDir 'Deltempo.exe'
$cliPath = Join-Path $toolsDir 'deltempo_cli.exe'

Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $guiPath -Url $guiUrl -CheckSum $guiHash -CheckSumType sha256
Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $cliPath -Url $cliUrl -CheckSum $cliHash -CheckSumType sha256

Install-BinFile -Name 'deltempo' -Path $guiPath
Install-BinFile -Name 'deltempo_cli' -Path $cliPath
