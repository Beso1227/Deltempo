$ErrorActionPreference = 'Stop'

# Deltempo Chocolatey install: download the official single-file executables
# from the GitHub release, verify SHA-256 (the release checksums.sha256
# values), and shim both binaries. Per release, bump $version and the four
# hashes together with deltempo.nuspec.
$version = '4.0.1'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition

if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo-arm64.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli-arm64.exe"
    $guiHash = '4301284FB08331C841A26A4D6B8918052671A67BB5F3ADDA880FA899A2D43BB0'
    $cliHash = 'CE6856FB4977D3227E937D922CD9A21B414EEE4C48A05D3D6D2F4C0B4585E89C'
}
else {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli.exe"
    $guiHash = '6F2A5C56AD8F6B0D8A24FE94B08CAC8CCD47E4AE42332D85630806AC670B75F3'
    $cliHash = 'CA6140D55A5E2FFE883266AF002DCD87BC86E61CBF128BC756D47D1339372874'
}

$guiPath = Join-Path $toolsDir 'Deltempo.exe'
$cliPath = Join-Path $toolsDir 'deltempo_cli.exe'

Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $guiPath -Url $guiUrl -CheckSum $guiHash -CheckSumType sha256
Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $cliPath -Url $cliUrl -CheckSum $cliHash -CheckSumType sha256

Install-BinFile -Name 'deltempo' -Path $guiPath
Install-BinFile -Name 'deltempo_cli' -Path $cliPath
