# Signs a Deltempo update manifest (schema v2) with the release ECDSA P-256 key.
#
# The signed bytes are EXACTLY UpdateManifest.ToCanonicalJson() in
# src/Deltempo.Core/Update/UpdateManifest.cs - if that format ever changes, this
# script must change with it (the -CanonicalOnly output is diffed against the
# C# canonical form in tests/review). All canonical fields are ASCII by
# construction (URLs, hex digests, versions, ISO dates), so the JSON string
# escaping here matches System.Text.Json's default encoder.
#
# Requires PowerShell 7+ ([System.Security.Cryptography.ECDsa]::ImportFromPem).
# The private key must come from the UPDATE_MANIFEST_PRIVATE_KEY_PEM CI secret
# (or a maintainer's local custody file) - never from this repository.
#
# Usage:
#   ./scripts/sign-update-manifest.ps1 -ManifestPath .\update-manifest.json `
#       -PrivateKeyPath $env:RUNNER_TEMP\signing.pem -OutPath .\update-manifest.signed.json
#   ./scripts/sign-update-manifest.ps1 -ManifestPath .\update-manifest.json `
#       -PrivateKeyPath dummy -OutPath dummy -CanonicalOnly   # print canonical form
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ManifestPath,
    [Parameter(Mandatory = $true)][string]$PrivateKeyPath,
    [Parameter(Mandatory = $true)][string]$OutPath,
    [switch]$CanonicalOnly
)

#Requires -Version 7.0
$ErrorActionPreference = 'Stop'

function JsonString([AllowNull()][string]$Value) {
    if ($null -eq $Value) { $Value = '' }
    return (ConvertTo-Json -InputObject $Value -Compress)
}

function ArtifactJson($Artifact) {
    if ($null -eq $Artifact) { return 'null' }
    $size = [long]$Artifact.sizeBytes
    return ('{{"downloadUrl":{0},"name":{1},"sha256":{2},"sizeBytes":{3}}}' -f `
        (JsonString $Artifact.downloadUrl), (JsonString $Artifact.name),
        (JsonString $Artifact.sha256), $size.ToString([System.Globalization.CultureInfo]::InvariantCulture))
}

$manifest = Get-Content -Raw -LiteralPath $ManifestPath | ConvertFrom-Json
$published = [System.DateTimeOffset]::Parse([string]$manifest.publishedAtUtc).UtcDateTime.ToString('o')
$canonical = '{"architecture":' + (JsonString $manifest.architecture) +
    ',"artifact":' + (ArtifactJson $manifest.artifact) +
    ',"channel":' + (JsonString $manifest.channel) +
    ',"cliArtifact":' + (ArtifactJson $manifest.cliArtifact) +
    ',"commitSha":' + (JsonString $manifest.commitSha) +
    ',"keyId":' + (JsonString $manifest.keyId) +
    ',"minimumSupportedWindows":' + (JsonString $manifest.minimumSupportedWindows) +
    ',"product":' + (JsonString $manifest.product) +
    ',"publishedAtUtc":"' + $published + '"' +
    ',"schemaVersion":' + ([long]$manifest.schemaVersion).ToString([System.Globalization.CultureInfo]::InvariantCulture) +
    ',"version":' + (JsonString $manifest.version) + '}'

if ($CanonicalOnly) {
    Write-Output $canonical
    return
}

$ecdsa = [System.Security.Cryptography.ECDsa]::Create()
try {
    $ecdsa.ImportFromPem((Get-Content -Raw -LiteralPath $PrivateKeyPath))
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($canonical)
    $signature = $ecdsa.SignData($bytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256)

    if (-not $ecdsa.VerifyData($bytes, $signature, [System.Security.Cryptography.HashAlgorithmName]::SHA256)) {
        throw 'Self-verification failed: signature does not verify against the signing key.'
    }

    $manifest.signature = [System.Convert]::ToBase64String($signature)
    $json = $manifest | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($OutPath, $json, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Signed manifest written to $OutPath (keyId=$($manifest.keyId), version=$($manifest.version))"
}
finally {
    $ecdsa.Dispose()
}
