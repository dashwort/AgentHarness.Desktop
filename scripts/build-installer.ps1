[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Archive,
    [Parameter(Mandatory)][long] $Build
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root 'artifacts/setup'
$payload = Join-Path $root "artifacts/installer-$Build"
New-Item -ItemType Directory -Path $output -Force | Out-Null
Expand-Archive -LiteralPath $Archive -DestinationPath $payload
$version = (Get-Content "$payload/version.txt" -Raw).Trim()
[IO.File]::WriteAllText("$payload/studio-build.txt", "$Build")
& $compiler /Qp "/O$output" "/DPayload=$payload" "/DStudioVersion=$version.$Build" "$PSScriptRoot/Studio.iss"
if ($LASTEXITCODE -ne 0) { throw 'Installer compile failed.' }

# Exercise the actual installer on a disposable hosted Windows runner.
$target = Join-Path $env:RUNNER_TEMP "Studio-$Build"
$process = Start-Process -WindowStyle Hidden -FilePath "$output/AgentHarness-Setup.exe" -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR=""$target""" -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "Install failed: $($process.ExitCode)" }
if ((Get-Content "$target/studio-build.txt" -Raw) -ne "$Build") { throw 'Incorrect installed build' }
foreach ($file in 'AgentHarness.Desktop.exe','AgentHarness.Desktop.dll','Studio.ico','AgentHarness.Desktop.pri') {
    if ((Get-FileHash "$target/$file").Hash -ne (Get-FileHash "$payload/$file").Hash) { throw "Mismatch: $file" }
}
