$ErrorActionPreference = 'Stop'

# Deltempo Chocolatey install: download the official single-file executables
# from the GitHub release, verify SHA-256 (the release checksums.sha256
# values), and shim both binaries. Per release, bump $version and the four
# hashes together with deltempo.nuspec.
$version = '4.0.4'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition

if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo-arm64.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli-arm64.exe"
    $guiHash = 'A27A7D50FB2B7E4DE715E4374BECFB2B1DF817448AFCB5928C3DEF537FC77609'
    $cliHash = '97E27D2D161F479597E6779F8B44E9863CC3C7BCCF399B1F255838D2FC161F2B'
}
else {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli.exe"
    $guiHash = 'E88F05BDFDA1BDBA7E678684186C4BFD366BF21DB5EB8EC184F199D9C85F1BE9'
    $cliHash = '585BB8951AC5B15C0723A0DAC051E0941C1729D918CCD7D9668F664BDAECA6D3'
}

$guiPath = Join-Path $toolsDir 'Deltempo.exe'
$cliPath = Join-Path $toolsDir 'deltempo_cli.exe'

Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $guiPath -Url $guiUrl -CheckSum $guiHash -CheckSumType sha256
Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $cliPath -Url $cliUrl -CheckSum $cliHash -CheckSumType sha256

Install-BinFile -Name 'deltempo' -Path $guiPath
Install-BinFile -Name 'deltempo_cli' -Path $cliPath
