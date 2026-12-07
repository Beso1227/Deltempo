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
    $guiHash = '43A4045041EA525921F79F5D7858A7F272462F97B0C4977F595270787441C7A5'
    $cliHash = '9A121F463C3707D168B796CB414D96FF0E2CF1A1D249526A561DCD957057AC59'
}
else {
    $guiUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/Deltempo.exe"
    $cliUrl = "https://github.com/Beso1227/Deltempo/releases/download/v$version/deltempo_cli.exe"
    $guiHash = '6C791054D159F63F487F31DE09D3C422CB681EEF0DB2CADCDDE64412E37AF9F9'
    $cliHash = 'EE76B7EACB3780F57AD6233DA1DB36B78067B4E5F75D3F1194A62F0F0D143C95'
}

$guiPath = Join-Path $toolsDir 'Deltempo.exe'
$cliPath = Join-Path $toolsDir 'deltempo_cli.exe'

Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $guiPath -Url $guiUrl -CheckSum $guiHash -CheckSumType sha256
Get-ChocolateyWebFile -PackageName $env:ChocolateyPackageName -FileFullPath $cliPath -Url $cliUrl -CheckSum $cliHash -CheckSumType sha256

Install-BinFile -Name 'deltempo' -Path $guiPath
Install-BinFile -Name 'deltempo_cli' -Path $cliPath
