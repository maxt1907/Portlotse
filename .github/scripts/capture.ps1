<# Renders the screenshots of all pages in demo mode (--demo --capture). #>
param(
    [Parameter(Mandatory)] [string] $AppFolder,
    [Parameter(Mandatory)] [string] $OutputFolder
)

$ErrorActionPreference = 'Stop'

# Windows limits a window to the size of the screen; the runners start with 1024×768.
Set-DisplayResolution -Width 1920 -Height 1080 -Force

New-Item -ItemType Directory -Force $OutputFolder | Out-Null
$output = (Resolve-Path $OutputFolder).Path
$app = Start-Process (Join-Path $AppFolder 'Portlotse.exe') -ArgumentList '--demo', '--capture', "`"$output`"" -PassThru
$null = $app.Handle
$finished = $app.WaitForExit(120000)
if (-not $finished) { $app.Kill($true) }
if (-not $finished -or $app.ExitCode -ne 0) {
    Get-Content (Join-Path $env:LOCALAPPDATA 'Portlotse/logs/*.log') | Write-Host
    throw $(if ($finished) { "Capturing failed with exit code $($app.ExitCode)" } else { 'Capturing timed out' })
}

foreach ($page in 'devices', 'auto-attach', 'settings') {
    foreach ($theme in 'light', 'dark') {
        foreach ($language in 'en', 'de') {
            $file = Get-Item (Join-Path $output "$page-$theme-$language.png")
            Write-Host "$($file.Name): $($file.Length) bytes"
        }
    }
}
