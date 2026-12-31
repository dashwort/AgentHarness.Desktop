[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string] $Exe,
    [string] $OllamaEndpoint,
    [switch] $CheckApprovals,
    [switch] $RestrictedRuntime
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class AgentHarnessSmokeDpi {
    [DllImport("user32.dll")] public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32.dll")] public static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
}
"@
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('AgentHarness-UI-' + [Guid]::NewGuid().ToString('N'))
$workspace = Join-Path $testRoot 'Workspace'
$null = New-Item -ItemType Directory -Path $workspace -Force
$studioFolder = New-Item -ItemType Directory -Path (Join-Path $testRoot 'Studio') -Force
$project = @{
    Folder = $workspace
    Access = 'Project'
    CommandsEnabled = $true
    ReviewFiles = $false
}
ConvertTo-Json -InputObject @{ Version = 3; Projects = @($project) } -Depth 4 |
    Set-Content (Join-Path $studioFolder.FullName 'projects.json') -Encoding utf8
$exePath = (Resolve-Path -LiteralPath $Exe).Path
$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = $exePath
$info.UseShellExecute = $false
$info.EnvironmentVariables['AGENTHARNESS_STUDIO_TEST_ROOT'] = $testRoot
if ($RestrictedRuntime) {
    $info.EnvironmentVariables['PATH'] = "$env:SystemRoot\System32;$env:SystemRoot"
    $info.EnvironmentVariables['DOTNET_ROOT'] = 'C:\Nonexistent-Dotnet-Validation'
    $info.EnvironmentVariables['DOTNET_ROOT_X64'] = 'C:\Nonexistent-Dotnet-Validation'
    $info.EnvironmentVariables['DOTNET_MULTILEVEL_LOOKUP'] = '0'
}
function Find-Control([string] $name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $root = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children, $condition)
    if (!$root) { return $null }
    $byName = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
}
function Wait-Control([string] $name) {
    for ($i = 0; $i -lt 150; $i++) {
        $element = Find-Control $name
        if ($element) { return $element }
        if ($process.HasExited) { throw "Process exited with $($process.ExitCode)" }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing UI control: $name"
}
function Invoke-Control([string] $name) {
    $element = Wait-Control $name
    Write-Verbose "Invoking $name ($($element.Current.ControlType.ProgrammaticName))"
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Select-Control([string] $name) {
    $element = Wait-Control $name
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    while ($element -and $element.Current.ControlType -ne [System.Windows.Automation.ControlType]::ListItem) {
        $element = $walker.GetParent($element)
    }
    if (!$element) { throw "Missing list item: $name" }
    $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
function Set-Control([string] $name, [string] $value) {
    $element = Wait-Control $name
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Open-NavigationIfHidden {
    if (!(Find-Control 'New chat')) {
        Invoke-Control 'Toggle conversations'
        $null = Wait-Control 'New chat'
    }
}
if ($OllamaEndpoint) {
    $url = [uri]$OllamaEndpoint
    if (!$url.IsLoopback -or $url.UserInfo) { throw 'Only local Ollama is allowed in this test.' }
    $folder = New-Item -ItemType Directory -Path (Join-Path $testRoot 'Studio') -Force
    $connection = @{ name = 'Local'; provider = 'ollama'; endpoint = $OllamaEndpoint; window = 4096 }
    $studio = @{ defaultProvider = 'Local'; providers = @($connection) }
    $studio | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $folder 'appsettings.json') -Encoding utf8
}
$process = New-Object System.Diagnostics.Process
$process.StartInfo = $info
$started = $false
try {
    $started = $process.Start()
    if (!$started) { throw 'Process did not start.' }
    $null = Wait-Control 'Archived'
    Invoke-Control 'New chat'
    $null = Wait-Control 'Toggle conversations'
    Open-NavigationIfHidden
    $process.Refresh()
    $handle = $process.MainWindowHandle
    $context = [AgentHarnessSmokeDpi]::GetWindowDpiAwarenessContext($handle)
    if (![AgentHarnessSmokeDpi]::AreDpiAwarenessContextsEqual($context, [IntPtr]::new(-4))) {
        throw 'The main window must use per-monitor V2 DPI awareness.'
    }
    Write-Output ("PASS per-monitor V2 DPI awareness at " + [AgentHarnessSmokeDpi]::GetDpiForWindow($handle) + " DPI")
    $process.Refresh()
    $foundModules = @()
    foreach ($module in $process.Modules) {
        if ($module.ModuleName -in @('coreclr.dll', 'Microsoft.UI.Xaml.dll')) {
            $foundModules += $module.ModuleName
            Write-Output ("MODULE " + $module.FileName)
            $appDir = [IO.Path]::GetDirectoryName($exePath).TrimEnd('\') + '\'
            if (!$module.FileName.StartsWith($appDir, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Runtime module is not app-local: $($module.FileName)"
            }
        }
    }
    foreach ($required in @('coreclr.dll', 'Microsoft.UI.Xaml.dll')) {
        if ($foundModules -notcontains $required) { throw "Missing loaded module: $required" }
    }
    $null = Wait-Control 'Toggle inspector'
    $openedInspector = $false
    if (!(Find-Control 'Overview')) {
        Invoke-Control 'Toggle inspector'
        $openedInspector = $true
        $null = Wait-Control 'Overview'
    }
    foreach ($name in @('Toggle conversations','Toggle inspector','Overview','Events','Usage','Settings','Message')) {
        $null = Wait-Control $name
        Write-Output "FOUND $name"
    }
    Invoke-Control 'Events'
    Invoke-Control 'Usage'
    Invoke-Control 'Overview'
    if ($openedInspector) { Invoke-Control 'Toggle inspector' }
    Open-NavigationIfHidden
    Start-Sleep -Milliseconds 600
    Invoke-Control 'Settings'
    $null = Wait-Control 'Add connection'
    Invoke-Control 'Updates'
    $null = Wait-Control 'Download updates automatically'
    Invoke-Control 'Settings file'
    $null = Wait-Control 'Open settings file'
    Invoke-Control 'Connections'
    if ($OllamaEndpoint) {
        Invoke-Control 'Edit connection'
        Invoke-Control 'Test connection'
        $null = Wait-Control 'Make default for new chats'
        Invoke-Control 'Save changes'
    } else {
        Invoke-Control 'Add connection'
        $null = Wait-Control 'Test connection'
        if ((Wait-Control 'Save connection').Current.IsEnabled) { throw 'Cannot save before testing.' }
        if (Find-Control 'Download model') { throw 'Unexpected model downloader.' }
        Invoke-Control 'Cancel'
        $null = Wait-Control 'Add connection'
        Invoke-Control 'Done'
    }
    Start-Sleep -Milliseconds 550
    Invoke-Control 'New chat'
    $null = Wait-Control 'Message'
    Invoke-Control 'Permissions'
    Invoke-Control 'Read-only'
    Start-Sleep -Milliseconds 350
    Invoke-Control 'Tools'
    foreach ($tool in @('List directory', 'Search content', 'Read file')) {
        $null = Wait-Control $tool
    }
    foreach ($tool in @('Write file','Edit file','Run command','Launch app','Execute code','Git diff')) {
        if (Find-Control $tool) { throw "Read only exposed $tool." }
    }
    Invoke-Control 'Tools'
    Start-Sleep -Milliseconds 450
    Invoke-Control 'Permissions'
    Invoke-Control 'Project'
    Start-Sleep -Milliseconds 400
    Write-Output 'PASS Read only mode and tool picker'
    if (!$RestrictedRuntime) {
        Invoke-Control 'Permissions'
        Invoke-Control 'Disable commands'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Permissions'
        Invoke-Control 'Enable commands with approval'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Tools'
        $null = Wait-Control 'Run command'
        $null = Wait-Control 'Edit file'
        if (Find-Control 'Launch app') { throw 'Project exposed launch_app.' }
        Invoke-Control 'Tools'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Permissions'
        Invoke-Control 'Full access'
        $null = Wait-Control 'Enable trusted host access?'
        Invoke-Control 'Cancel'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Permissions'
        Invoke-Control 'Full access'
        Invoke-Control 'Enable trusted access'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Tools'
        $null = Wait-Control 'Run command'
        Invoke-Control 'Tools'
        Start-Sleep -Milliseconds 350
        Invoke-Control 'Permissions'
        Invoke-Control 'Project'
        Write-Output 'PASS Project mode and command picker'
        Write-Output 'PASS Full access confirmation and return to Project'
    }
    if ($OllamaEndpoint) {
        Start-Sleep -Milliseconds 900
        $path = Join-Path $testRoot 'Studio/appsettings.json'
        for ($i = 0; $i -lt 75; $i++) {
            $saved = Get-Content $path -Raw | ConvertFrom-Json
            if ($saved.providers[0].model) { break }
            Start-Sleep -Milliseconds 200
        }
        if (!$saved.providers[0].model) { throw 'Use a server with one installed chat model.' }
        Set-Control 'Message' 'Reply with just HELLO'
        Invoke-Control 'Send message'
        $null = Wait-Control 'Completed'
        Write-Output 'PASS local Ollama reply'
        Start-Sleep -Milliseconds 700
        Set-Control 'Message' 'Describe every city on Earth in detail.'
        Invoke-Control 'Send message'
        Start-Sleep -Milliseconds 200
        Invoke-Control 'Stop generation'
        $null = Wait-Control 'Cancelled'
        Write-Output 'PASS live cancellation'
        if ($CheckApprovals) {
            Invoke-Control 'New chat'
            Start-Sleep -Milliseconds 700
            Invoke-Control 'Permissions'
            Invoke-Control 'Review file changes'
            Start-Sleep -Milliseconds 500
            $null = Wait-Control 'Send message'
            $file = Join-Path $workspace 'smoke-check.txt'
            $request = 'Call search_tools with {"query":"write_file"} first. Then use write_file to create only smoke-check.txt containing HELLO. Stop when denied.'
            Set-Control 'Message' $request
            Invoke-Control 'Send message'
            $null = Wait-Control 'write_file'
            Invoke-Control 'Deny'
            Start-Sleep -Milliseconds 200
            if (Find-Control 'Stop generation') { Invoke-Control 'Stop generation' }
            $null = Wait-Control 'Send message'
            if (Test-Path -LiteralPath $file) { throw 'Denied action created a file.' }
            Invoke-Control 'New chat'
            Start-Sleep -Milliseconds 850
            Set-Control 'Message' $request
            Invoke-Control 'Send message'
            for ($attempt = 0; $attempt -lt 4; $attempt++) {
                $null = Wait-Control 'Approve once'
                $details = Wait-Control 'Exact tool arguments'
                $details.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
                Start-Sleep -Milliseconds 250
                $controls = [System.Windows.Automation.TreeScope]::Descendants
                $arguments = $details.FindAll($controls, [System.Windows.Automation.Condition]::TrueCondition)
                $match = $arguments | Where-Object { $_.Current.Name -match '(?s)^\s*\{.*"path"\s*:\s*"(?:\./)?smoke-check\.txt".*\}' }
                if ($match -and (Find-Control 'write_file')) { break }
                Invoke-Control 'Deny'
                Start-Sleep -Milliseconds 250
                if (Find-Control 'Send message') {
                    Set-Control 'Message' 'Retry write_file. The path must be ./smoke-check.txt and content HELLO.'
                    Invoke-Control 'Send message'
                }
            }
            if (!$match) { throw 'Unexpected file argument. No approval granted.' }
            Invoke-Control 'Approve once'
            for ($i = 0; $i -lt 60 -and !(Test-Path -LiteralPath $file); $i++) { Start-Sleep -Milliseconds 100 }
            if ((Get-Content -Raw -LiteralPath $file).Trim() -ne 'HELLO') { throw 'Approval produced unexpected contents.' }
            if (Find-Control 'Stop generation') { Invoke-Control 'Stop generation' }
            $null = Wait-Control 'Send message'
            Write-Output 'PASS approval and denial in isolated workspace'
        }
    }
    Set-Control 'Message' 'Keep this draft while configuring Ollama'
    Invoke-Control 'Settings'
    $null = Wait-Control 'Add connection'
    Invoke-Control 'Done'
    $editor = Wait-Control 'Message'
    $value = $editor.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    if ($value -ne 'Keep this draft while configuring Ollama') { throw 'Settings lost the draft.' }
    if ($OllamaEndpoint) {
        $saved = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        $saved.providers[0].endpoint = 'http://127.0.0.1:1'
        $saved.providers[0].PSObject.Properties.Remove('keyEndpoint')
        $saved | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $path -Encoding utf8
        Invoke-Control 'New chat'
        $null = Wait-Control 'Retry'
        Start-Sleep -Milliseconds 450
        Set-Control 'Message' 'Retain this unsent draft'
        Invoke-Control 'Retry'
        Start-Sleep -Milliseconds 400
        Invoke-Control 'Settings'
        Invoke-Control 'Edit connection'
        $null = Wait-Control 'Test connection'
        Invoke-Control 'Cancel'
        Invoke-Control 'Done'
        Start-Sleep -Milliseconds 450
        $box = Wait-Control 'Message'
        $draft = $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        if ($draft -ne 'Retain this unsent draft') { throw 'Connection recovery lost the draft.' }
        Write-Output 'PASS saved JSON, external edit, outage and direct Settings recovery'
    }
    Write-Output 'PASS native startup, inspector, provider settings, new chat and draft preservation'
}
finally {
    if ($started -and !$process.HasExited) {
        $null = $process.CloseMainWindow()
        if (!$process.WaitForExit(5000)) { $process.Kill(); $process.WaitForExit() }
    }
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    $resolved = [IO.Path]::GetFullPath($testRoot)
    if ($resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -match '^AgentHarness-UI-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
