# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
New versions are added by [release-please](https://github.com/googleapis/release-please) from the commit messages.

## 0.1.0 (2026-12-22)


### Added

* Phase 0 scaffolding ([#2](https://github.com/maxt1907/Portlotse/issues/2)) ([51b3d57](https://github.com/maxt1907/Portlotse/commit/51b3d57db016f510669e2dabf33ab53ec0a23e41))
* Phase 1 – usbipd core ([#3](https://github.com/maxt1907/Portlotse/issues/3)) ([c7a6cd8](https://github.com/maxt1907/Portlotse/commit/c7a6cd88baa452c72cc9f5c926a50e3e6d02e74e))
* Phase 2 – app shell and Phase 2b – startup check ([#4](https://github.com/maxt1907/Portlotse/issues/4)) ([5256984](https://github.com/maxt1907/Portlotse/commit/52569849aef7d7ba2ef61aae6000e3e23a851bb4))
* Phase 3 – device list and device actions ([#7](https://github.com/maxt1907/Portlotse/issues/7)) ([08da347](https://github.com/maxt1907/Portlotse/commit/08da347acad90524b639bc844ff5f474f14b298e))
* Phase 4 – live updates ([#8](https://github.com/maxt1907/Portlotse/issues/8)) ([6776c67](https://github.com/maxt1907/Portlotse/commit/6776c6760f275bd6b830ceeb73dffbf1ad871a95))
* Phase 5 – settings, autostart, tray ([#9](https://github.com/maxt1907/Portlotse/issues/9)) ([a7eebb7](https://github.com/maxt1907/Portlotse/commit/a7eebb74883d0c5e28854d09cbc7aa94ea21c301))
* Phase 6 – auto-attach ([#11](https://github.com/maxt1907/Portlotse/issues/11)) ([909669d](https://github.com/maxt1907/Portlotse/commit/909669d144a0f87453c118604becb4d70aa430a9))
* Phase 7 – installer, portable ZIP and nightly builds ([#12](https://github.com/maxt1907/Portlotse/issues/12)) ([edab161](https://github.com/maxt1907/Portlotse/commit/edab161171bc1113a1abb476f68921a739c9388e))


### Fixed

* correct WSL detection; add working style to AGENTS.md ([#5](https://github.com/maxt1907/Portlotse/issues/5)) ([956876d](https://github.com/maxt1907/Portlotse/commit/956876d58546e3bede3fb56e29202e55010921a7))

## [Before 0.1.0, in detail]

### Added

- Installer (per user, without administrator rights) and portable ZIP, both with SHA256 checksums.
- "Nightly" pre-release, rebuilt from every change on `main`.
- Screenshots, rendered by the app itself with `--demo --capture <folder>`.
- `--exit` ends the running Portlotse.
- About page: AI and trademark notices, third-party material, links.
- Auto-attach rules, created from the device menu or on the Auto-attach page. A device with a serial number is recognized at every USB port, any other one at the port it was using; the rule editor shows which applies and why.
- Rules act when a device is plugged in, when Portlotse starts and when WSL starts, also while only the tray icon is there. WSL is only started if "Start WSL when attaching a device" is on.
- Failed automatic attaches are retried after 2, 5 and 15 s, then the rule is paused until "Retry"; a declined administrator prompt pauses it right away.
- Input devices and hubs are only attached automatically after a confirmation when the rule is created.
- Device names of your own, shown in the device list, the tray menu, the rules and notifications.
- Windows notifications when a device was attached automatically or a rule was paused (can be turned off).
- "Pause auto-attach" in the tray menu.
- Settings, saved in `%LOCALAPPDATA%\Portlotse\settings.json`: language, theme, refresh interval, start with Windows, keep running in the tray, start WSL when attaching.
- Language setting: System (German if Windows is displayed in German, otherwise English), English or German, with "Restart now".
- Tray icon with a menu: open, attached devices (click to detach) and exit. Closing the window keeps Portlotse running in the tray (can be turned off).
- Start with Windows, in the tray or with a window; the entry follows when the app folder changes.
- The window opens with its last size, position and maximized state, always on a visible monitor.
- Optionally start the default WSL distribution when attaching a device while none is running.
- Starting Portlotse again shows the window of the running app.
- Live updates: the device list follows plugging and unplugging (`CM_Register_Notification`, debounced), with polling every 5 s as a fallback (paused while minimized).
- Device list groups: "Attached to WSL", "Connected devices" and the collapsed "Saved, not connected" with the last connection time, "Remove share" and "Remove all" (one administrator prompt).
- Last-seen times per device in `%LOCALAPPDATA%\Portlotse\last-seen.json`.
- WSL status in the device list: all running WSL 2 distributions, or "Waiting for WSL" while there is none.
- Stopping or starting the usbipd service is noticed while Portlotse runs: the setup page appears and disappears by itself. An action that fails because of the stopped service offers "Start service" in its error message.
- Parser tests against real usbipd-win 5.3.0 output.
- `THIRD-PARTY-NOTICES.md`, also part of the app folder.
- App shell: DI/hosting (`Microsoft.Extensions.Hosting`), file logging to `%LOCALAPPDATA%\Portlotse\logs` (daily files, 7 kept), main window with Mica, custom title bar and navigation (Devices, Auto-attach, Settings, About).
- Theme System/Light/Dark, applied instantly; "System" follows Windows theme changes live, including the caption buttons.
- English and German resources for all UI strings, including localized usbipd error messages.
- Demo mode `--demo` with sample devices in every state (`FakeUsbipdClient`); `--demo-status <status>` shows the setup page in demo mode.
- Startup check (`IPrerequisiteChecker`): usbipd-win path (Program Files, then current PATH from process/machine/user scope), version ≥ 5.0, service `usbipd`, WSL (`wsl.exe` present and `wsl --status` successful; installed and running distributions).
- Setup page shown instead of the device list while a prerequisite is missing: "Install/update with winget" (visible winget window), "Start service" (elevated `sc start usbipd`), links to the usbipd-win releases and the WSL docs, "Check again"; re-checks when the window is reactivated.
- Windows implementations: elevated runner (`runas`), visible process runner, service status via `ServiceController`.
- Device list with state badges and an "Attached to WSL" section.
- One-click attach (binds first if needed) and detach, per-device progress and cancel, errors as InfoBar.
- Device menu: bind, unbind (also for disconnected devices, by GUID), detach and unbind, copy instance ID.
- "Force share" (`bind --force`) with a confirmation explaining the effect and how to undo it.
- Confirmation before attaching an input device or hub, based on the Windows device class (the name is only the fallback).
- App icon (EXE, window, taskbar, title bar).
- Minimum window size 720×480; state badges are hidden on narrow windows.
- CI builds are versioned `<next version>-ci.<run>+<sha>`.
- `IProcessRunner`/`ProcessRunner`: asynchronous process execution with timeout, cancellation and process-tree kill; `IElevatedRunner` abstraction for `runas`.
- usbipd output parsing: `usbipd state` JSON (tolerant of BOM, CRLF/LF, unknown fields), `usbipd --version`, and `usbipd: error:` messages mapped to typed `UsbipdErrorKind`s.
- `UsbipdClient`: state, version, attach, detach (waits until the detach is visible), bind/unbind (elevated); mutating calls are serialized.
- `DeviceStateService` with diff logic (added/removed/changed, keyed by instance ID).
- Solution scaffolding: `Portlotse.Core` (net10.0), `Portlotse.Windows`, `Portlotse.App` (WinUI 3, unpackaged, Windows App SDK self-contained) and `Portlotse.Core.Tests`.
- Shared build settings (`Directory.Build.props`) and central package management (`Directory.Packages.props`).
- `Portlotse.Linux.slnf` for building and testing the platform-independent core on Linux.
- `tests/Fixtures/SOURCE.md`: usbipd-win CLI reference (state JSON schema, commands, exit codes, messages) derived from the v5.3.0 source, plus synthetic fixtures to be validated against real output.

### Changed

- The app folder only contains the control texts for English and German, and the downloads contain no debug symbols.
- Closing the window no longer cancels a running device action; it finishes in the background.
- New app icon: "USB Stick" from Microsoft's Fluent UI System Icons (MIT) on a blue background.
- The title bar is 48 px high, matching the caption buttons.
- CI/release workflows use `actions/checkout@v7`, `actions/setup-dotnet@v6` and `actions/upload-artifact@v7` (Node 24).
