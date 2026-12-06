# Generates a new Deltempo update-manifest signing keypair (ECDSA P-256).
#
# Requires PowerShell 7+.
#
# Rotation procedure:
#   1. Run this script with the new key id (e.g. deltempo-release-2026b).
#   2. Add the printed PUBLIC key to EmbeddedTrustedKeys in
#      src/Deltempo.Core/Update/ManifestSignatureVerifier.cs, KEEPING the previous
#      anchor trusted for one release cycle (clients already shipped must verify
#      the first manifest signed with the new key).
#   3. Store the private PEM as the GitHub Actions secret
#      UPDATE_MANIFEST_PRIVATE_KEY_PEM and in an offline password manager.
#      Never commit it, never paste it into issues/PRs/logs.
#   4. Delete every local copy of the private PEM after step 3.
#   5. Ship a release signed with the new key; after that release is live and
#      clients have moved past it, drop the previous anchor.
#
# Example:
#   ./scripts/new-update-signing-key.ps1 -KeyId deltempo-release-2026b `
#       -PrivateKeyPath C:\Users\you\deltempo-update-signing-private.pem
[CmdletBinding()]
param(
    [string]$KeyId = 'deltempo-release-2026b',
    [Parameter(Mandatory = $true)][string]$PrivateKeyPath,
    [switch]$Force
)

#Requires -Version 7.0
$ErrorActionPreference = 'Stop'

if ((Test-Path -LiteralPath $PrivateKeyPath) -and -not $Force) {
    throw "Refusing to overwrite existing file: $PrivateKeyPath (pass -Force to replace)"
}

$ecdsa = [System.Security.Cryptography.ECDsa]::Create(
    [System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    $privatePem = $ecdsa.ExportECPrivateKeyPem()
    $publicB64 = [System.Convert]::ToBase64String($ecdsa.ExportSubjectPublicKeyInfo())
}
finally {
    $ecdsa.Dispose()
}

[System.IO.File]::WriteAllText($PrivateKeyPath, $privatePem, [System.Text.UTF8Encoding]::new($false))

Write-Host ''
Write-Host "Key id:        $KeyId"
Write-Host "Private key:   $PrivateKeyPath  (store ONLY in CI secret UPDATE_MANIFEST_PRIVATE_KEY_PEM + password manager, then delete local copies)"
Write-Host "Public key b64 (embed in ManifestSignatureVerifier.EmbeddedTrustedKeys):"
Write-Host $publicB64
