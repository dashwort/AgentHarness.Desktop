[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string] $Archive
)

$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath $Archive).Path
$expected = (Get-Content -LiteralPath ($path + '.sha256')).Split(' ')[0]
$actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
if ($actual -ne $expected) {
    throw 'The package checksum does not match.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($path)
try {
    $names = @($zip.Entries | ForEach-Object FullName)
    $required = @(
        'AgentHarness.Desktop.exe',
        'Studio.ico',
        'Studio.png',
        'AgentHarness.Desktop.pri',
        'App.xbf',
        'MainWindow.xbf',
        'InspectorView.xbf',
        'coreclr.dll',
        'Microsoft.ui.xaml.dll',
        'README.txt',
        'version.txt'
    )
    foreach ($name in $required) {
        if ($names -notcontains $name) {
            throw "Missing package file: $name"
        }
    }

    if ($names -match '\.pdb$|(^|/)\.env($|\.)') {
        throw 'The package contains development or environment files.'
    }

    Write-Output "Verified $($names.Count) files and SHA-256 $actual"
}
finally {
    $zip.Dispose()
}
