<#
  Runs the published app on a real desktop (the CI runner) and fails if it does not behave: window, tray, single
  instance, placement, language, auto-attach, exit.
  The runner has no usbipd, so everything except the setup page uses demo mode.
#>
param(
    [Parameter(Mandatory)] [string] $AppFolder,
    [Parameter(Mandatory)] [string] $OutputFolder
)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path (Join-Path $AppFolder 'Portlotse.exe')).Path
$data = Join-Path $env:LOCALAPPDATA 'Portlotse'
$demoSettings = Join-Path $data 'settings-demo.json'
New-Item -ItemType Directory -Force $OutputFolder | Out-Null

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -Namespace Native -Name User32 -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
[DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr window);
[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
'@

function Get-Log { (Get-Content (Join-Path $data 'logs/*.log') -Raw -ErrorAction SilentlyContinue) -join "`n" }

function Assert($condition, [string] $message) {
    if (-not $condition) { throw "FAILED: $message" }
    Write-Host "ok: $message"
}

function Wait-Until([scriptblock] $condition, [string] $message, [int] $seconds = 20) {
    $end = (Get-Date).AddSeconds($seconds)
    while (-not (& $condition)) {
        if ((Get-Date) -gt $end) { throw "FAILED (timeout): $message" }
        Start-Sleep -Milliseconds 200
    }
    Write-Host "ok: $message"
}

# Number of matches, to wait for a new line in a log that already has some.
function Measure-Log([string] $pattern) { [regex]::Matches((Get-Log), $pattern).Count }

function Get-Window([System.Diagnostics.Process] $process) { $process.Refresh(); $process.MainWindowHandle }

function Wait-Window([System.Diagnostics.Process] $process) {
    Wait-Until { $process.HasExited -or (Get-Window $process) -ne 0 } 'window is open'
    if ($process.HasExited) { throw "FAILED: the app exited with code $($process.ExitCode)" }
}

function Close-ToTray([System.Diagnostics.Process] $process) {
    $before = Measure-Log 'polling paused: True'
    [void]$process.CloseMainWindow()
    Wait-Until { (Get-Window $process) -eq 0 } 'window is hidden'
    Wait-Until { (Measure-Log 'polling paused: True') -gt $before } 'hiding pauses polling'
    Start-Sleep -Seconds 1
    Assert (-not $process.HasExited) 'app keeps running in the tray'
}

# A second start must hand over to the running app and exit.
function Open-Again([string[]] $arguments) {
    $second = Start-Process $exe -ArgumentList $arguments -PassThru
    $null = $second.Handle
    Assert ($second.WaitForExit(20000)) 'second instance exits'
    Assert ($second.ExitCode -eq 0) "second instance exits with code 0 (is $($second.ExitCode))"
}

function Save-Screenshot([string] $name) {
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $bitmap.Save((Join-Path (Resolve-Path $OutputFolder) "$name.png"))
    $graphics.Dispose(); $bitmap.Dispose()
}

function Find-Element([IntPtr] $window, $property, [string] $value) {
    $script:element = $null
    Wait-Until {
        $script:element = [System.Windows.Automation.AutomationElement]::FromHandle($window).FindFirst(
            'Descendants', [System.Windows.Automation.PropertyCondition]::new($property, $value))
        $null -ne $script:element
    } "found '$value'"
    $script:element
}

# Menus and dialogs may live in a window of their own.
function Find-InApp([System.Diagnostics.Process] $process, $property, [string] $value) {
    $ofProcess = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $wanted = [System.Windows.Automation.PropertyCondition]::new($property, $value)
    $script:element = $null
    Wait-Until {
        foreach ($top in [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $ofProcess)) {
            $script:element = $top.FindFirst('Descendants', $wanted)
            if ($null -ne $script:element) { break }
        }
        $null -ne $script:element
    } "found '$value'"
    $script:element
}

function Assert-InWindow([System.Diagnostics.Process] $process, $element, [string] $message) {
    $window = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Window $process)).Current.BoundingRectangle
    $bounds = $element.Current.BoundingRectangle
    Assert (-not $element.Current.IsOffscreen -and -not $bounds.IsEmpty -and $window.Contains($bounds)) "$message ($bounds in $window)"
}

$byName = [System.Windows.Automation.AutomationElement]::NameProperty
$byId = [System.Windows.Automation.AutomationElement]::AutomationIdProperty
$select = [System.Windows.Automation.SelectionItemPattern]::Pattern
$invoke = [System.Windows.Automation.InvokePattern]::Pattern

try {
    foreach ($asset in 'Assets/app-icon.ico', 'Assets/app-icon-48.png', 'Assets/usb.ids', 'THIRD-PARTY-NOTICES.md', 'RestartAgent.exe') {
        Assert (Test-Path (Join-Path $AppFolder $asset)) "$asset is part of the app"
    }

    Write-Host '--- demo: window, minimize, placement'
    $app = Start-Process $exe -ArgumentList '--demo', '--verbose' -PassThru
    $null = $app.Handle
    Wait-Window $app
    Assert ((Get-Log) -match 'Portlotse \d+\.\d+\.\d+-(ci|nightly)\.\d+\+[0-9a-f]{7} started') 'CI version is shown'
    Assert ((Get-Log) -match 'Language: en-US \(setting System') 'English on an English Windows'
    Wait-Until { (Get-Log) -match 'Tray icon shown' } 'tray icon is shown'
    $null = Find-Element (Get-Window $app) $byName 'Connected devices'
    Save-Screenshot 'devices'

    Write-Host '--- demo: search'
    $null = Find-Element (Get-Window $app) $byName 'Arduino Uno'
    $null = Find-Element (Get-Window $app) $byName 'Arduino SA · 2341:0043 · Bus ID 1-2 · COM4'
    $box = (Find-Element (Get-Window $app) $byId 'DeviceSearch').FindFirst('Descendants',
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit))
    (Find-Element (Get-Window $app) $byName 'Refresh device list').SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait('^f')
    Wait-Until { $box.Current.HasKeyboardFocus } 'Ctrl+F goes to the search box'
    [System.Windows.Forms.SendKeys]::SendWait('qinheng')
    # Under "Saved, not connected", which is collapsed otherwise.
    $null = Find-Element (Get-Window $app) $byName 'USB Serial'
    $null = Find-Element (Get-Window $app) $byName 'No connected device matches the search.'
    Start-Sleep -Seconds 1
    Save-Screenshot 'search'
    $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
    $null = Find-Element (Get-Window $app) $byName 'Arduino Uno'

    $window = Get-Window $app
    [void][Native.User32]::ShowWindow($window, 6)
    Wait-Until { (Get-Log) -match 'polling paused: True' } 'minimizing pauses polling'
    [void][Native.User32]::ShowWindow($window, 9)
    Wait-Until { (Get-Log) -match '(?s)polling paused: True.*polling paused: False' } 'restoring resumes polling'
    # Only a change is saved, so without moving the window there may be no file yet.
    [void][Native.User32]::MoveWindow($window, 120, 90, 900, 600, $true)
    Wait-Until {
        $script:restored = (Get-Content $demoSettings -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json).window
        $script:restored.x -eq 120 -and $script:restored.y -eq 90
    } 'moving the window saves its position'
    [void][Native.User32]::ShowWindow($window, 3)
    Start-Sleep -Seconds 1

    Write-Host '--- demo: tray, second instance'
    Close-ToTray $app
    $saved = (Get-Content $demoSettings -Raw | ConvertFrom-Json).window
    Write-Host "placement before: $restored, saved: $saved"
    Assert $saved.isMaximized 'maximized state is saved'
    Assert ($saved.width -eq $restored.width -and $saved.x -eq $restored.x) 'restored size is saved, not the maximized one'

    Open-Again '--demo'
    Wait-Window $app
    Assert ([Native.User32]::IsZoomed((Get-Window $app))) 'window is maximized again'
    foreach ($cycle in 1..2) {
        Close-ToTray $app
        Open-Again '--demo'
        Wait-Window $app
    }
    Close-ToTray $app

    Write-Host '--- demo: change the language'
    Open-Again '--demo'
    Wait-Window $app
    $window = Get-Window $app
    (Find-Element $window $byName 'Settings').GetCurrentPattern($select).Select()
    $language = Find-Element $window $byId 'Language'
    (Find-Element $window $byId 'CheckNow').GetCurrentPattern($invoke).Invoke()
    $null = Find-Element $window $byName "You’re up to date"
    Start-Sleep -Seconds 1
    Save-Screenshot 'settings-en'
    $language.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    (Find-Element $window $byName 'Deutsch').GetCurrentPattern($select).Select()
    $restart = Find-Element $window $byId 'RestartNow'
    Start-Sleep -Seconds 1
    Save-Screenshot 'settings-restart'
    $resumed = Measure-Log 'polling paused: False'
    # The app ends during the call, which UI Automation reports as an error.
    try { $restart.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { Write-Host "Invoke: $_" }
    Assert ($app.WaitForExit(20000)) 'app exits to restart'
    Wait-Until { $script:app = Get-Process Portlotse -ErrorAction SilentlyContinue | Select-Object -First 1; $null -ne $script:app } 'app is running again'
    $null = $app.Handle
    Wait-Window $app
    Wait-Until { (Measure-Log 'polling paused: False') -gt $resumed } 'polling runs after starting maximized'
    $window = Get-Window $app
    (Find-Element $window $byName 'Einstellungen').GetCurrentPattern($select).Select()
    $null = Find-Element $window $byName 'Mit Windows starten'
    Start-Sleep -Seconds 1
    Save-Screenshot 'settings-de'
    Close-ToTray $app
    Stop-Process $app -Force
    $app.WaitForExit()

    Write-Host '--- demo: start in the tray, exit when the window is closed'
    $settings = Get-Content $demoSettings -Raw | ConvertFrom-Json
    $settings.minimizeToTray = $false
    $settings | ConvertTo-Json | Set-Content $demoSettings
    $shown = Measure-Log 'Tray icon shown'
    $app = Start-Process $exe -ArgumentList '--demo', '--minimized' -PassThru
    $null = $app.Handle
    Wait-Until { (Measure-Log 'Tray icon shown') -gt $shown } 'tray icon is shown'
    Start-Sleep -Seconds 5
    Assert ((Get-Window $app) -eq 0) '--minimized opens no window'
    Open-Again '--demo'
    Wait-Window $app
    [void]$app.CloseMainWindow()
    Assert ($app.WaitForExit(20000)) 'app exits with the window'
    Assert ($app.ExitCode -eq 0) "exit code is 0 (is $($app.ExitCode))"

    Write-Host '--- demo: auto-attach rule'
    $app = Start-Process $exe -ArgumentList '--demo', '--verbose' -PassThru
    $null = $app.Handle
    Wait-Window $app
    (Find-InApp $app $byId 'AutoAttachItem').GetCurrentPattern($select).Select()
    (Find-InApp $app $byId 'AddRule').GetCurrentPattern($invoke).Invoke()
    (Find-InApp $app $byName 'Arduino Uno').GetCurrentPattern($invoke).Invoke()
    (Find-InApp $app $byId 'RuleName').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Test board')
    Start-Sleep -Seconds 1
    Save-Screenshot 'rule-editor'
    (Find-InApp $app $byId 'PrimaryButton').GetCurrentPattern($invoke).Invoke()
    Wait-Until { (Get-Log) -match 'Auto-attach rule \S+: \S+DEMO0000000000000001 is attached' } 'the rule attaches the device'
    $null = Find-InApp $app $byName 'Test board'
    Start-Sleep -Seconds 1
    Save-Screenshot 'auto-attach'
    $paused = Measure-Log 'polling paused: True'
    [void][Native.User32]::ShowWindow((Get-Window $app), 6)
    Start-Sleep -Seconds 2
    Assert ((Measure-Log 'polling paused: True') -eq $paused) 'polling goes on while a rule is active'
    [void][Native.User32]::ShowWindow((Get-Window $app), 9)
    [void]$app.CloseMainWindow()
    Assert ($app.WaitForExit(20000)) 'app exits with the window'
    $settings = Get-Content $demoSettings -Raw | ConvertFrom-Json
    Assert ($settings.autoAttachRules.Count -eq 1 -and $settings.autoAttachRules[0].serial -eq 'DEMO0000000000000001') 'the rule is saved with the serial number'
    Assert ($settings.deviceAliases[0].name -eq 'Test board') 'the name is saved'

    Write-Host '--- demo: new version (in German, see above)'
    $settings.PSObject.Properties.Remove('lastUpdateCheck')
    $settings | ConvertTo-Json -Depth 5 | Set-Content $demoSettings
    $app = Start-Process $exe -ArgumentList '--demo', '--demo-update' -PassThru
    $null = $app.Handle
    Wait-Window $app
    $turnOff = Find-InApp $app $byId 'DontShowAgain'
    Start-Sleep -Seconds 1
    Save-Screenshot 'update'
    foreach ($id in 'PrimaryButton', 'SecondaryButton', 'CloseButton', 'DontShowAgain') {
        Assert-InWindow $app (Find-InApp $app $byId $id) "$id of the update dialog is visible"
    }
    $turnOff.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    (Find-InApp $app $byId 'CloseButton').GetCurrentPattern($invoke).Invoke()
    Wait-Until { (Get-Content $demoSettings -Raw | ConvertFrom-Json).checkForUpdates -eq $false } '"Don''t show again" turns the check off'
    (Find-InApp $app $byName 'Einstellungen').GetCurrentPattern($select).Select()
    (Find-InApp $app $byId 'CheckNow').GetCurrentPattern($invoke).Invoke()
    $null = Find-InApp $app $byName 'Version 99.0.0 ist verfügbar'
    $updateNow = Find-InApp $app $byId 'UpdateNow'
    Start-Sleep -Seconds 1
    Save-Screenshot 'settings-updates'
    Assert-InWindow $app $updateNow '"Update now" is visible in the settings without scrolling'
    (Find-InApp $app $byName 'Info').GetCurrentPattern($select).Select()
    $notice = Find-InApp $app $byName '100 % KI-generiert'
    Start-Sleep -Seconds 1
    Assert-InWindow $app $notice 'the AI notice is visible without scrolling'
    Save-Screenshot 'about'
    [void]$app.CloseMainWindow()
    Assert ($app.WaitForExit(20000)) 'app exits with the window'

    Write-Host '--- demo: start WSL (in German)'
    $app = Start-Process $exe -ArgumentList '--demo', '--demo-wsl-stopped' -PassThru
    $null = $app.Handle
    Wait-Window $app
    $startWsl = Find-InApp $app $byId 'StartWsl'
    Start-Sleep -Seconds 1
    Save-Screenshot 'wsl-stopped'
    Assert-InWindow $app $startWsl '"Start WSL" is visible'
    $startWsl.GetCurrentPattern($invoke).Invoke()
    $null = Find-InApp $app $byName 'WSL läuft: Ubuntu, Debian – verbundene Geräte sind in allen verfügbar'
    Wait-Until {
        $null -eq [System.Windows.Automation.AutomationElement]::FromHandle((Get-Window $app)).FindFirst(
            'Descendants', [System.Windows.Automation.PropertyCondition]::new($byId, 'StartWsl'))
    } '"Start WSL" is hidden while WSL is running'
    [void]$app.CloseMainWindow()
    Assert ($app.WaitForExit(20000)) 'app exits with the window'

    Write-Host '--- without usbipd: setup page'
    $app = Start-Process $exe -ArgumentList '--verbose' -PassThru
    $null = $app.Handle
    Wait-Window $app
    Wait-Until { (Get-Log) -match 'Prerequisites: UsbipdMissing' } 'prerequisite check reports UsbipdMissing'
    Close-ToTray $app
    Stop-Process $app -Force

    Assert ((Get-Log) -notmatch '\[CRT\]') 'no critical error is logged'
}
catch {
    Save-Screenshot 'failure'
    throw
}
finally {
    Write-Host '--- log'
    Write-Host (Get-Log)
    Get-Process Portlotse -ErrorAction SilentlyContinue | Stop-Process -Force
}
