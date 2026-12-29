[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\desktop')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\AgentHarness.Desktop\AgentHarness.Desktop.csproj'
$destination = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$stage = Join-Path $destination ('stage-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $stage 'app'
New-Item -ItemType Directory -Path $app -Force | Out-Null

try {
    dotnet publish $project -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false -p:PublishSingleFile=false -p:CopyOutputSymbolsToPublishDirectory=false -p:DebugType=None -p:DebugSymbols=false -o $app
    if ($LASTEXITCODE -ne 0) {
        throw 'Desktop publish failed.'
    }

    $exe = Join-Path $app 'AgentHarness.Desktop.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw 'The published executable was not found.'
    }

    $version = dotnet msbuild $project -p:Configuration=Release -p:Platform=x64 -target:GetBuildVersion -getProperty:NuGetPackageVersion
    if ($LASTEXITCODE -ne 0 -or !$version) { throw 'Could not read the Git version.' }
    $version | Set-Content -LiteralPath (Join-Path $app 'version.txt') -Encoding ascii

    @'
AgentHarness Studio
===================

Extract the entire ZIP to a folder and run AgentHarness.Desktop.exe.
Requires 64-bit Windows 10 version 2004 or later, or Windows 11.
Conversation data is stored under LocalAppData\AgentHarness\Studio.
Choose a workspace and configure a model in Settings to use a live provider.
'@ | Set-Content -LiteralPath (Join-Path $app 'README.txt') -Encoding utf8

    $archive = Join-Path $destination "AgentHarness-Studio-$version-win-x64.zip"
    $temporaryArchive = Join-Path $stage 'package.zip'
    Compress-Archive -Path (Join-Path $app '*') -DestinationPath $temporaryArchive
    Move-Item -LiteralPath $temporaryArchive -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    "$hash  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath ($archive + '.sha256') -Encoding ascii
    Write-Output $archive
}
finally {
    $resolvedStage = [System.IO.Path]::GetFullPath($stage)
    $prefix = $destination.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if ($resolvedStage.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $resolvedStage)) {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
