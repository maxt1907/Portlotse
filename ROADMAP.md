# Roadmap

Each phase = one branch + one PR with green CI. Details in `AGENTS.md`.

## Phase 0 – Scaffolding ✅
- [x] Solution `Portlotse.sln` + `Portlotse.Linux.slnf`
- [x] Projects `Portlotse.Core` (net10.0), `Portlotse.Windows`, `Portlotse.App` (WinUI 3, unpackaged), `Portlotse.Core.Tests`
- [x] `Directory.Build.props` (Nullable, TreatWarningsAsErrors, LangVersion latest)
- [x] CI green: Linux job (Core tests) + Windows job (build, publish, artifact)

## Phase 1 – usbipd core (testable on Linux) ✅
- [x] `IProcessRunner` (async, timeout, cancellation, kill process tree)
- [x] JSON models for `usbipd state`, validated against real fixtures (usbipd-win 5.3.0)
- [x] `UsbipdClient`: state, attach, detach, bind/unbind (via `IElevatedRunner`), version check
- [x] Error parser for `usbipd: error:` messages → typed errors
- [x] Serializing queue for mutating calls
- [x] `DeviceStateService` with diff logic
- [x] Unit tests for all of the above

## Phase 2 – App shell ✅
- [x] DI/hosting, file logging
- [x] Main window: Mica, custom title bar, NavigationView (Devices, Auto-attach, Settings, About)
- [x] Theme System/Light/Dark, switchable instantly (persisted with the settings service in Phase 5)
- [x] resw de-DE/en-US, all strings via `x:Uid`/ResourceLoader
- [x] Demo mode `--demo` with FakeUsbipdClient

## Phase 2b – Startup check ✅
- [x] `IPrerequisiteChecker`: usbipd (path, version ≥ 5), service, WSL (`wsl.exe` exists and `wsl --status` exit code 0; distributions via `wsl -l [--running] -q`)
- [x] Setup page with "Install/update with winget", "Start service", "Check again"
- [x] Tests with fake runner for all states

## Phase 3 – Device list ✅
- [x] List with state badges, "Attached to WSL" section
- [x] One-click attach (incl. bind) and detach (optional unbind)
- [x] ProgressRing per device, cancel, errors as InfoBar
- [x] Context menu (Bind, Unbind, Create rule, Copy instance ID) – "Create rule" is disabled until Phase 6
- [x] Elevation via `runas` for bind/unbind
- [x] "Force share" (`bind --force`) in the context menu, with confirmation
- [x] Confirmation before attaching input devices and hubs
- [x] 48 px title bar, minimum window size, narrow layout
- [x] App icon (`assets/`): EXE, window/taskbar, title bar (tray follows in Phase 5)
- [x] CI builds are versioned `0.1.0-ci.<run>+<sha>`

## Phase 4 – Live updates ✅
- [x] `DeviceChangeWatcher` (CM_Register_Notification via CsWin32)
- [x] Debounce + fallback polling
- [x] Diff updates in the ObservableCollection (selection preserved)
- [x] WSL status display ("Waiting for WSL")
- [x] Device list groups: attached, connected, "Saved, not connected" (last seen, remove share, remove all)
- [x] Input device detection by device class (CfgMgr), name heuristic as fallback
- [x] Detect the usbipd service being stopped or started while running
- [x] New app icon (USB Stick from Fluent UI System Icons)

## Phase 5 – Settings, autostart, tray ✅
- [x] SettingsService (atomic, versioned)
- [x] Settings page: language (System/English/German, with restart notice), theme, polling, tray, autostart, WSL auto-start
- [x] Restore the last window size, position and maximized state on startup, always on a visible monitor
- [x] Autostart via HKCU\…\Run with `--minimized`
- [x] Tray icon (app icon) with menu (Open, attached devices, Exit)
- [x] Closing to the tray hides the window; one running instance

## Phase 6 – Auto-attach ✅
- [x] Rules (VID:PID, serial, InstanceId): create, edit, delete
- [x] AutoAttachService with backoff and pause after repeated failures
- [x] Auto-attach also triggers when WSL starts (the device was waiting for WSL)
- [x] Device aliases: user-defined display name per device, stored with the rules, shown everywhere including the tray
- [x] Notification on automatic attach / failure (Windows notification, tray icon as fallback)
- [x] Input devices and hubs only after a confirmation when the rule is created
- [x] Tray menu: "Pause auto-attach"

## Phase 7 – Release ✅
- [x] Release automation with release-please
- [x] Portable ZIP and Inno Setup installer (per-user, no admin rights, must work with winget later); no MSIX
- [x] Rolling "nightly" pre-release on every push to `main`
- [x] Screenshot mode `--capture`, workflow `screenshots.yml`
- [x] Finalize README with screenshots, CHANGELOG
- [x] About page with version, license, AI and trademark notices
- [x] Publish output without unused languages and symbols

## Phase 8 – Update check ✅
- [x] Check the latest GitHub release when the app starts with a window, at most once in 24 hours; pre-releases are ignored, errors are only logged
- [x] Dialog "Version X is available": "Update now", "What's new", "Not now", "Don't show again"
- [x] "Update now": download the installer, verify its SHA256 file, run it silently, start the app again; the portable version opens the release page
- [x] Settings: "Check for updates on startup" (on by default), "Check now"
- [x] README: privacy note; About page: the AI notice is clearly visible

## Phase 9 – Better device names ✅
- [x] Vendor name from the VID (`usb.ids` from linux-usb.org, bundled, with attribution; updated when a release is built)
- [x] Product name reported by the device itself instead of generic driver names, with the usbipd description as fallback
- [x] Alias > reported name > usbipd description in the device list, the tray menu, notifications and rules; second line: vendor · VID:PID · bus ID
- [x] Search box above the device list (name, alias, vendor, VID:PID; Ctrl+F), also for "Saved, not connected"

## Phase 10 – Polish ✅
- [x] Settings: "Check now" shows a status icon (green checkmark "You're up to date" / info "Version X is available" with "Update now" / warning on error)
- [x] Settings: updates section further up, sensible order of the sections
- [x] Tray menu: attached devices with "Detach", then up to 5 recently connected, plugged-in devices with "Attach" (confirmation for input devices kept), then "Open", "Pause auto-attach", "Exit"
- [x] Installer: license page (MIT) plus notice: 100 % AI-generated, as is without warranty, not affiliated with Microsoft or usbipd-win, requires usbipd-win
- [x] Release files `Portlotse-<version>-setup-win-x64.exe` and `Portlotse-<version>-portable-win-x64.zip` (each with `.sha256`), also for nightly; README and update checker adapted
  - Decided: no second upload under the old name. 0.1.0 and 0.2.0 look for `Portlotse-<version>-win-x64-setup.exe`, so for 0.3.0 they open the release page and have to be updated by hand once.
- [x] Update check finds the installer by the pattern `*-setup-win-x64.exe` (and its `.sha256`), so later renames do not break "Update now"
- [x] Device list: COM port of serial devices in the second line (vendor · VID:PID · bus ID · COM3), also searchable
- [x] Devices page: "Start WSL" if no distribution is running
- [x] Fingerprint readers need the same confirmation as input devices

## Phase 11 – winget distribution (planned)
- [ ] winget manifests (`PackageIdentifier` maxt1907.Portlotse, `InstallerType` inno, `Scope` user, usbipd-win as a dependency if supported)
- [ ] Workflow that submits new versions with winget-releaser (classic PAT in the secret `WINGET_TOKEN`, no pre-releases or nightly builds)
- [ ] `docs/winget.md`: first submission by hand with wingetcreate

## After the first release
- [ ] Verify `v0.1.0`: merge the release pull request → tag, ZIP, installer and SHA256 on the GitHub release

## Later / ideas
- More languages
- Show multiple WSL distros
- Hyper-V clients (if supported by usbipd)
