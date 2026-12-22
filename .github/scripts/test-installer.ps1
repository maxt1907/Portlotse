<#
  Installs, upgrades and uninstalls Portlotse silently and fails if something is missing or left behind.
  The account of the CI runner is an administrator, so "no UAC prompt" can only be checked by hand.
#>
param([Parameter(Mandatory)] [string] $Setup)

$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path $Setup).Path
$app = Join-Path $env:LOCALAPPDATA 'Programs\Portlotse'
$exe = Join-Path $app 'Portlotse.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Portlotse.lnk'
# The same key as in RegistryInstallationSource.cs, and InstallLocation is what it reads.
$uninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D1F6C52-3B7E-4E0B-9C55-6A2B8F4D7E13}_is1'
$log = Join-Path ([System.IO.Path]::GetTempPath()) 'portlotse-setup.log'

function Assert($condition, [string] $message) {
    if (-not $condition) { throw "FAILED: $message" }
    Write-Host "ok: $message"
}

function Get-Autostart {
    (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).Portlotse
}

function Invoke-Setup([string] $file, [string[]] $arguments) {
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process $file -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"") + $arguments) -PassThru
    $null = $process.Handle
    if (-not $process.WaitForExit(180000)) { $process.Kill($true); throw "FAILED: $file timed out" }
    Assert ($process.ExitCode -eq 0) "$(Split-Path $file -Leaf) exits with code 0 (is $($process.ExitCode)) after $([int]$timer.Elapsed.TotalSeconds) s"
}

# In the tray, without a window: the hardest case for an installer.
function Start-App {
    $process = Start-Process $exe -ArgumentList '--minimized' -PassThru
    $null = $process.Handle
    Start-Sleep -Seconds 5
    Assert (-not $process.HasExited) 'the installed app runs in the tray'
    $process
}

# The installer continues in a second process with the wizard.
function Find-InWizard($type, [string] $name) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $type),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::IsOffscreenProperty, $false))
    for ($i = 0; $i -lt 100; $i++) {
        foreach ($window in [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $setupWindow)) {
            $found = $window.FindAll('Descendants', $condition) | Where-Object { $_.Current.Name -like $name } | Select-Object -First 1
            if ($found) { return $found }
        }
        Start-Sleep -Milliseconds 200
    }
    $names = [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Descendants', $condition) | ForEach-Object { $_.Current.Name }
    throw "FAILED: '$name' is not in the wizard. There are: $($names -join ' | ')"
}

try {
    Write-Host '--- license and notice, in German'
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $type = [System.Windows.Automation.ControlType]
    $setupWindow = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'TWizardForm')
    $wizard = Start-Process $Setup -ArgumentList '/LANG=de' -PassThru
    (Find-InWizard $type::RadioButton '*akzeptiere*').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    (Find-InWizard $type::Button 'Weiter*').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $notice = (Find-InWizard $type::Text '*KI-generiert*').Current.Name
    foreach ($part in '100 %', 'ohne jede Gewährleistung', 'Microsoft', 'usbipd-win 5.0') {
        Assert ($notice.Contains($part)) "the notice contains '$part'"
    }
    $wizard.Kill($true)
    $wizard.WaitForExit()

    Write-Host '--- install'
    Invoke-Setup $Setup '/TASKS=autostart'
    Assert (Test-Path $exe) "installed to $app"
    Assert (Test-Path $shortcut) 'start menu shortcut'
    Assert (Test-Path "HKCU:\$uninstallKey") 'registered for the current user'
    Assert ((Get-ItemProperty "HKCU:\$uninstallKey").InstallLocation -eq "$app\") 'the install folder is registered'
    Assert (-not (Test-Path "HKLM:\$uninstallKey")) 'not registered for all users'
    Assert ((Get-Autostart) -eq "`"$exe`" --minimized") "starts with Windows: $(Get-Autostart)"
    Assert (-not (Get-ChildItem $app -Recurse -Filter *.pdb)) 'no symbols'

    Write-Host '--- upgrade while the app is running'
    $running = Start-App
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' Portlotse
    Invoke-Setup $Setup '/TASKS=autostart'
    Assert ($running.WaitForExit(1000)) 'the running app was closed'
    Assert ($running.ExitCode -eq 0) "the app ended by itself (exit code $($running.ExitCode))"
    Assert ($null -eq (Get-Autostart)) 'an upgrade does not turn "Start with Windows" on again'

    Assert ($null -eq (Get-Process Portlotse -ErrorAction SilentlyContinue)) 'a silent upgrade does not start the app'

    Write-Host '--- update from within the app'
    $running = Start-App
    Invoke-Setup $Setup '/RELAUNCH=1'
    Assert ($running.WaitForExit(1000)) 'the running app was closed'
    for ($i = 0; $i -lt 50 -and -not (Get-Process Portlotse -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 200 }
    $updated = Get-Process Portlotse -ErrorAction SilentlyContinue
    Assert ($updated -and $updated.Path -eq $exe) 'the updated app was started'
    Stop-Process $updated -Force
    $updated.WaitForExit()

    Write-Host '--- uninstall while the app is running'
    $running = Start-App
    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' Portlotse "`"$exe`""
    Invoke-Setup (Join-Path $app 'unins000.exe') @()
    Assert ($running.WaitForExit(1000)) 'the running app was closed'
    # The uninstaller deletes itself a moment after it has ended.
    for ($i = 0; $i -lt 50 -and (Test-Path $app); $i++) { Start-Sleep -Milliseconds 200 }
    Assert (-not (Test-Path $app)) 'the app folder is gone'
    Assert (-not (Test-Path $shortcut)) 'the shortcut is gone'
    Assert (-not (Test-Path "HKCU:\$uninstallKey")) 'the registration is gone'
    Assert ($null -eq (Get-Autostart)) 'the autostart entry is gone, also if the app created it'
}
catch {
    if (Test-Path $log) { Get-Content $log -Tail 60 | Write-Host }
    throw
}
finally {
    if ($wizard -and -not $wizard.HasExited) { $wizard.Kill($true) }
    Get-Process Portlotse -ErrorAction SilentlyContinue | Stop-Process -Force
}
