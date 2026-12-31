[CmdletBinding()]
param([Parameter(Mandatory=$true)][string] $Exe)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$root = Join-Path ([IO.Path]::GetTempPath()) ('AgentHarness-ProfileTest-' + [Guid]::NewGuid().ToString('N'))
$studio = Join-Path $root 'Studio'
$workspace = Join-Path $root 'Workspace'
$chats = Join-Path $studio 'conversations'
$null = New-Item -ItemType Directory -Path $chats, $workspace -Force
$process = $null

function Find-Control([string] $name) {
    $byProcess = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children, $byProcess)
    if (!$window) { return $null }
    $byName = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
}

function Wait-Control([string] $name) {
    for ($i = 0; $i -lt 150; $i++) {
        $control = Find-Control $name
        if ($control) { return $control }
        if ($process.HasExited) { throw "Studio exited with $($process.ExitCode)" }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing control: $name"
}

function Invoke-Control([string] $name) {
    $control = Wait-Control $name
    $control.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Start-Studio {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = (Resolve-Path -LiteralPath $Exe).Path
    $info.UseShellExecute = $false
    $info.EnvironmentVariables['AGENTHARNESS_STUDIO_TEST_ROOT'] = $root
    $script:process = New-Object System.Diagnostics.Process
    $process.StartInfo = $info
    if (!$process.Start()) { throw 'Studio did not start.' }
}

function Stop-Studio {
    if ($process -and !$process.HasExited) {
        $null = $process.CloseMainWindow()
        if (!$process.WaitForExit(5000)) { $process.Kill(); $process.WaitForExit() }
    }
}

try {
    $original = ConvertTo-Json -InputObject @(@{ Folder = $workspace; Access = 2; EnabledTools = $null }) -Depth 5
    $original | Set-Content -LiteralPath (Join-Path $studio 'projects.json') -Encoding utf8
    $ids = @()
    for ($i = 0; $i -lt 2; $i++) {
        $id = [Guid]::NewGuid().ToString('N')
        $ids += $id
        $chat = @{
            schemaVersion = 1; id = $id; title = "Legacy chat $i"; workspace = $workspace
            model = 'example'; messages = @(); revision = 1; updated = [DateTimeOffset]::UtcNow.ToString('o')
            options = @{ provider = 'ollama'; model = 'example'; access = 1 }
        }
        if ($i -eq 0) {
            $plan = @{ items = @('Inspect files','Build changes','Run tests'); cursor = 1; blocker = 'Missing project file' }
            $chat.messages = @(@{ role = 1; text = 'Review needed'; activities = @(); plan = $plan })
        }
        $chat | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $chats "$id.json") -Encoding utf8
    }

    Start-Studio
    $null = Wait-Control 'Legacy chat 0'
    $null = Wait-Control 'Legacy chat 1'
    Invoke-Control 'Open chat Legacy chat 0'
    foreach ($name in @('1 of 3 complete', 'Done', 'Blocked', 'Queued', 'Missing project file')) {
        $null = Wait-Control $name
    }
    Invoke-Control 'Collapse task plan'
    $null = Wait-Control 'Expand task plan'
    $null = Wait-Control '1/3'
    $null = Wait-Control 'Missing project file'
    if (Find-Control 'Queued') { throw 'Collapsed plan still shows queued steps.' }
    Invoke-Control 'Expand task plan'
    $null = Wait-Control 'Queued'
    Write-Output 'PASS task timeline, compact step counter and blocker'
    $null = Wait-Control 'Model and reasoning settings'
    Invoke-Control 'Settings'
    Invoke-Control 'Settings file'
    $null = Wait-Control 'Open settings file'
    Invoke-Control 'Done'
    Start-Sleep -Milliseconds 500
    Invoke-Control 'Model and reasoning settings'
    $null = Wait-Control 'Choose model'
    Invoke-Control 'Choose model'
    $null = Wait-Control 'Test connection'
    Invoke-Control 'Cancel'
    Start-Sleep -Milliseconds 500
    Invoke-Control 'Permissions'
    $null = Wait-Control 'Full access'
    if (Find-Control ([char]0x2713 + '  Full access')) { throw 'Host access was granted.' }
    Invoke-Control ([char]0x2713 + '  Project')
    Start-Sleep -Milliseconds 500
    Invoke-Control 'Tools'
    $null = Wait-Control 'Read file'
    if (Find-Control 'Run command') { throw 'Host commands were enabled.' }
    Invoke-Control 'Tools'
    Write-Output 'PASS legacy startup, chats, settings, model and restricted tools'
    Stop-Studio

    $projectFile = Join-Path $studio 'projects.json'
    $project = Get-Content -LiteralPath $projectFile -Raw | ConvertFrom-Json
    if ($project.Version -ne 3 -or $project.Projects[0].Access -ne 'Project' -or
        $project.Projects[0].CommandsEnabled -or !$project.Projects[0].ReviewFiles) {
        throw 'Unexpected migrated project permissions.'
    }
    if (@(Get-ChildItem -LiteralPath $studio -Filter 'projects.json.*.bak').Count -ne 1) {
        throw 'Missing project backup.'
    }
    foreach ($id in $ids) {
        $chat = Get-Content -LiteralPath (Join-Path $chats "$id.json") -Raw | ConvertFrom-Json
        if ($chat.options.access -ne 'Project' -or $chat.options.commandsEnabled -or !$chat.options.reviewFiles) {
            throw 'Unexpected migrated chat permissions.'
        }
        if (@(Get-ChildItem -LiteralPath $chats -Filter "$id.json.*.bak").Count -ne 1) {
            throw 'Missing chat backup.'
        }
    }

    $unsupported = '{"Version":99,"Projects":[]}'
    $unsupported | Set-Content -LiteralPath $projectFile -Encoding utf8
    Start-Studio
    $null = Wait-Control 'Back up and reset'
    Invoke-Control 'Cancel'
    Start-Sleep -Milliseconds 500
    Invoke-Control 'Settings'
    Invoke-Control 'Settings file'
    $null = Wait-Control 'Open settings file'
    Invoke-Control 'Done'
    Start-Sleep -Milliseconds 500
    Invoke-Control 'New project'
    $null = Wait-Control 'Back up and reset'
    Invoke-Control 'Back up and reset'
    Start-Sleep -Milliseconds 500
    $reset = Get-Content -LiteralPath $projectFile -Raw | ConvertFrom-Json
    if ($reset.Version -ne 3 -or @($reset.Projects).Count -ne 0) { throw 'Reset failed.' }
    $backups = @(Get-ChildItem -LiteralPath $studio -Filter 'projects.json.*.bak')
    if (!($backups | Where-Object { (Get-Content -LiteralPath $_.FullName -Raw).Trim() -eq $unsupported })) {
        throw 'Unsupported settings were not backed up.'
    }
    Write-Output 'PASS unsupported settings recovery and retry'
}
finally {
    Stop-Studio
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    $resolved = [IO.Path]::GetFullPath($root)
    if ($resolved.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -match '^AgentHarness-ProfileTest-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
