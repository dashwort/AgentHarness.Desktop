param(
    [Parameter(Mandatory)]
    [string] $AssemblyPath,
    [switch] $TestTranslations
)

$ErrorActionPreference = 'Stop'
$previousCulture = [System.Globalization.CultureInfo]::CurrentUICulture

try {
    $assembly = [System.Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
    $type = $assembly.GetType('AgentHarness.Desktop.DesktopText', $true)
    $lookup = $type.GetMethod('Get', [System.Reflection.BindingFlags]'Static,NonPublic')

    foreach ($culture in @('en-US', 'fr-CA')) {
        [System.Globalization.CultureInfo]::CurrentUICulture = [System.Globalization.CultureInfo]::GetCultureInfo($culture)
        $expectedSave = 'Save'

        if ($TestTranslations -and $culture -eq 'fr-CA') {
            $expectedSave = 'Enregistrer'
        }

        $save = $lookup.Invoke($null, @('Save'))
        $fallback = $lookup.Invoke($null, @('ContextWindow'))

        if ($save -ne $expectedSave -or $fallback -ne 'Context window') {
            throw "Resource lookup failed for $culture. Save: $save. ContextWindow: $fallback."
        }
    }

    Write-Output 'Desktop resource lookup passed.'
}
finally {
    [System.Globalization.CultureInfo]::CurrentUICulture = $previousCulture
}
