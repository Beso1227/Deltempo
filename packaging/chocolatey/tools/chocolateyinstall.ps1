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
    $guiHash = 'AB3352DA15F7FF170F4A139BF7EB11D7DB7F0560C853933BBDA397DD207747FB'
    $cliHash = '30C7BC4EE3E28DA7805E6E0D4C03C86590694084626E5F439147F3340BDC6544'
}
else {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli.exe"
    $guiHash = 'D76ADE0E0FDA5941C6643D180AE55D7295F2D7B0830837ADA7AD413DE15B8775'
    $cliHash = 'AC20F91DDFC2E3ECDEF4056CFF068F226CD6E98459044BCC09E3262FA7137419'
}

$guiPath = Join-Path $toolsDir 'Deltempo.exe'
$cliPath = Join-Path $toolsDir 'deltempo_cli.exe'

Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $guiPath -Url $guiUrl -CheckSum $guiHash -CheckSumType sha256
Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $cliPath -Url $cliUrl -CheckSum $cliHash -CheckSumType sha256

Install-BinFile -Name 'deltempo' -Path $guiPath
Install-BinFile -Name 'deltempo_cli' -Path $cliPath
