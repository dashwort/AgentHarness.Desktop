$ErrorActionPreference = 'Stop'
$folder = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
New-Item -ItemType Directory $folder | Out-Null
$key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    $public = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
    $file = Join-Path $folder 'AgentHarness-Setup.exe'
    'fixture' | Set-Content $file
    $params = @{ Directory=$folder; Build=42; PublicKey=$public; Signer=$key; Notes='Notes'; Version='0.6.0' }
    & "$PSScriptRoot/sign-release.ps1" @params -Channel Dev
    & "$PSScriptRoot/sign-release.ps1" @params -Channel Stable
    $manifest = Get-Content "$folder/update.json" -Raw | ConvertFrom-Json
    if ($manifest.Channel -ne 'Stable' -or $manifest.Sha256 -ne (Get-FileHash $file).Hash) { throw 'Bad promotion' }
    & "$PSScriptRoot/sign-release.ps1" @params -Channel Dev
    'changed' | Set-Content $file
    $rejected = $false
    try { & "$PSScriptRoot/sign-release.ps1" @params -Channel Stable }
    catch { $rejected = $_.Exception.Message -eq 'Dev installer does not match signed build.' }
    if (!$rejected) { throw 'Accepted altered installer' }
    'PASS verified promotion and tamper rejection'
} finally {
    $key.Dispose()
    Get-ChildItem -LiteralPath $folder -File | Remove-Item
    Remove-Item -LiteralPath $folder
}
