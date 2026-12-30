[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Directory,
    [Parameter(Mandatory)][ValidateSet('Dev','Stable')][string] $Channel,
    [Parameter(Mandatory)][long] $Build,
    [Parameter(Mandatory)][string] $Version,
    [Parameter(Mandatory)][string] $Notes,
    [string] $PublicKey = (Get-Content "$PSScriptRoot/update-public-key.txt" -Raw).Trim(),
    [Security.Cryptography.ECDsa] $Signer
)
$ErrorActionPreference = 'Stop'
$manifest = Join-Path $Directory 'update.json'
$hash = (Get-FileHash -LiteralPath "$Directory/AgentHarness-Setup.exe" -Algorithm SHA256).Hash
$algorithm = [Security.Cryptography.HashAlgorithmName]::SHA256
if (!$Signer) {
    $Signer = [Security.Cryptography.ECDsa]::Create()
    $Signer.ImportPkcs8PrivateKey([Convert]::FromBase64String($env:UPDATE_SIGNING_KEY), [ref]$null)
}
if ([Convert]::ToBase64String($Signer.ExportSubjectPublicKeyInfo()) -cne $PublicKey) { throw 'Signing key mismatch.' }
if ($Channel -eq 'Stable') {
    $raw = [IO.File]::ReadAllBytes($manifest)
    if (!$Signer.VerifyData($raw, [IO.File]::ReadAllBytes("$manifest.sig"), $algorithm)) { throw 'Invalid Dev signature.' }
    $dev = [Text.Encoding]::UTF8.GetString($raw) | ConvertFrom-Json
    if ($dev.Channel -cne 'Dev' -or $dev.Build -ne $Build -or $dev.Sha256 -cne $hash) {
        throw 'Dev installer does not match signed build.'
    }
    $Version = $dev.Version
}
$body = [ordered]@{ Build=$Build; Channel=$Channel; Version=$Version; Sha256=$hash; Notes=$Notes }
$bytes = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Compress))
[IO.File]::WriteAllBytes($manifest, $bytes)
[IO.File]::WriteAllBytes("$manifest.sig", $Signer.SignData($bytes, $algorithm))
