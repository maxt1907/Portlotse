# Portlotse

A native Windows 11 UI for [usbipd-win](https://github.com/dorssel/usbipd-win): attach USB devices to WSL 2 with one click, see live what is currently attached, and let selected devices attach automatically.

"Portlotse" is German for harbour pilot.

> [!WARNING]
> **100 % AI-generated.** The code, tests, documentation and screenshots of this project were written entirely by an AI (Claude Code by Anthropic). The maintainer defined the requirements and tested the results but did not review the code line by line.
> The app runs `usbipd` with administrator rights (for `bind`/`unbind`). **Use at your own risk**, without any warranty. Please report bugs as issues.

> [!NOTE]
> **Independent project.** Portlotse is not affiliated with, endorsed by, or sponsored by Microsoft Corporation or the usbipd-win project.
> Windows, WSL and Windows Subsystem for Linux are trademarks of the Microsoft group of companies. All other trademarks are the property of their respective owners.
> Portlotse does not include usbipd-win; it invokes the separately installed program. usbipd-win is licensed under its own terms (GPL-3.0).

## Features

- **Never freezes.** Every action runs in the background, has a timeout and can be cancelled. If something fails, you get an error message instead of a frozen window.
- **One click** to attach a device to WSL 2 (it is shared automatically if needed) and to detach it.
- **Live device list** that follows plugging and unplugging, and shows what is attached to WSL right now.
- **Auto-attach** per device, also while only the tray icon is there.
- **Recognizable names:** the vendor and the name the device reports itself instead of "USB Mass Storage Device", or a name of your own.
- **Search** by name, vendor or VID:PID.
- **Update check:** tells you about a new version and installs it with one click.
- **Setup check:** detects a missing or outdated usbipd-win and offers to install it with winget.
- **Fits in:** Fluent Design with Mica, light and dark theme, English and German, tray icon, start with Windows.

## Screenshots

| Light | Dark |
|---|---|
| ![Device list, light theme](docs/screenshots/devices-light-en.png) | ![Device list, dark theme](docs/screenshots/devices-dark-en.png) |
| ![Auto-attach rules, light theme](docs/screenshots/auto-attach-light-en.png) | ![Auto-attach rules, dark theme](docs/screenshots/auto-attach-dark-en.png) |
| ![Settings, light theme](docs/screenshots/settings-light-en.png) | ![Settings, dark theme](docs/screenshots/settings-dark-en.png) |

The screenshots show the demo mode with sample devices.

## Requirements

- Windows 10 (1809+) or Windows 11, x64
- [usbipd-win](https://github.com/dorssel/usbipd-win) 5.0 or later: `winget install --exact dorssel.usbipd-win`
- WSL 2 with an up-to-date kernel: `wsl --update`

## Installation

If usbipd-win is missing, Portlotse offers to install it when it starts.

| | |
|---|---|
| **Installer** (recommended) | Download `Portlotse-<version>-setup-win-x64.exe` from [Releases](../../releases/latest) and run it. It installs for your account only, into `%LOCALAPPDATA%\Programs\Portlotse`, and needs no administrator rights. Updates keep your settings. |
| **Portable** | Download `Portlotse-<version>-portable-win-x64.zip` from [Releases](../../releases/latest), extract it and run `Portlotse.exe`. |
| **winget** | Planned. |
| **Nightly** | The [nightly pre-release](../../releases/tag/nightly) is built from every change. It is **untested**. |

Every download has a `.sha256` file. To compare:

```powershell
Get-FileHash .\Portlotse-*-win-x64* -Algorithm SHA256
```

Uninstall Portlotse in the Windows settings under **Apps**. Your settings and logs in `%LOCALAPPDATA%\Portlotse` are kept; delete the folder if you no longer need them.

### Updates

When Portlotse starts with a window, it looks for a new version, at most once a day. **Update now** downloads the installer, checks its SHA256 hash, installs the update and starts Portlotse again. The portable version opens the download page instead. You can also run the installer of a new version yourself.

Under **Settings** you can turn the check off or start it with **Check now**. From 0.3.0 on, the installer has a new file name, which 0.1.0 and 0.2.0 do not know: install 0.3.0 by hand once.

## Privacy

Portlotse collects no data and has no telemetry. It only connects to the internet for updates:

- **Update check:** a request to `api.github.com` for the latest version. As with every website you open, GitHub sees your IP address. Portlotse sends nothing about you, your computer or your devices, not even its own version. Turn it off with **Settings** → **Check for updates on startup**.
- **Update now:** downloads the installer from `github.com`, only when you click it.

If you let Portlotse install usbipd-win, winget downloads it. GitHub's handling of requests is described in the [GitHub Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

## Usage

**Attach to WSL** shares the device first if necessary (one administrator prompt, the sharing persists) and **Detach** returns it to Windows. The device menu (right click, Shift+F10 or the "…" button) offers more:

- bind, unbind, detach and unbind
- force share (`bind --force`), which takes the device away from Windows until you unbind it
- rename, auto-attach this device, copy the instance ID

Devices are shown with your own name if you gave them one, otherwise with the name they report themselves, otherwise with the one from Windows. The search box (Ctrl+F) looks for all of them, the vendor and the VID:PID, also under "Saved, not connected". Serial devices show their COM port, and you can search for it, e.g. `COM3`.

If WSL is not running, **Start WSL** on the Devices page starts the default distribution. It keeps running until you exit Portlotse.

Attaching an input device, a fingerprint reader or a hub asks for confirmation first, because Windows can no longer use it.

"Saved, not connected" lists shared devices that are not plugged in. **Remove share** makes usbipd forget one of them. **Remove all** does this for all of them with a single administrator prompt, which names the Windows command prompt (`cmd.exe`) because it runs `usbipd unbind` once per device.

Closing the window keeps Portlotse running in the tray. Click the tray icon to open the window again; its menu (right click) detaches the attached devices and attaches one of the five most recently connected ones with one click, pauses auto-attach, and exits Portlotse. You can turn this off under **Settings**, where you also find the language, the theme, starting with Windows, the refresh interval, notifications, the update check, and an option to start WSL when attaching a device.

### Auto-attach

**Auto-attach this device** in the device menu, or **Add rule** on the Auto-attach page, creates a rule. The device is then attached when it is plugged in, when Portlotse starts and when WSL starts.

- **Which device?** One with a serial number is recognized at every USB port. Without one, Windows identifies it by the port, so the rule only applies to that port. The rule editor shows which one applies.
- **WSL is not running?** The rule waits for it. Portlotse only starts WSL itself if you turned that on in the settings.
- **Attaching fails?** Portlotse tries again after 2, 5 and 15 seconds and then pauses the rule; **Retry** on the Auto-attach page resumes it.
- **You detached the device?** It stays detached until you plug it in again.
- **Input devices, fingerprint readers and hubs** need a confirmation when you create the rule, because Windows loses them every time.

### Command line

| Option | Effect |
|---|---|
| `--minimized` | Start in the tray without a window |
| `--exit` | End the running Portlotse |
| `--verbose` | Write debug output to the log |
| `--demo` | Demo mode with sample devices, without usbipd or WSL calls |
| `--demo --demo-status <status>` | Demo mode showing the setup page (`UsbipdMissing`, `UsbipdOutdated`, `ServiceStopped`, `WslMissing`) |
| `--demo --demo-update` | Demo mode reporting a new version |
| `--demo --demo-wsl-stopped` | Demo mode in which WSL is not running yet |
| `--demo --capture <folder>` | Render the screenshots and exit |

### Files

| Location | Content |
|---|---|
| `%LOCALAPPDATA%\Portlotse\settings.json` | Settings, rules and device names |
| `%LOCALAPPDATA%\Portlotse\last-seen.json` | When each device was last connected |
| `%LOCALAPPDATA%\Portlotse\logs` | Log files of the last 7 days, and `setup.log` of the last update |
| `%LOCALAPPDATA%\Portlotse\updates` | Downloaded installer, deleted at the next start |
| `HKCU\Software\Classes` (`AppUserModelId`, `CLSID`) | Registration for Windows notifications |

## FAQ

**Which WSL distribution gets the device?**
All of them. An attached device is available in all running WSL 2 distributions, because they share one kernel.

**Why does Windows SmartScreen warn me?**
Because Portlotse is not code-signed; a certificate costs money every year. Click **More info** → **Run anyway**. The `.sha256` files let you check that the download is intact.

**Why does the first start take so long?**
The first start after installing or extracting can take 10–15 seconds, because Windows Defender scans the files of the app once. Later starts are instant.

## Build

Windows (full solution, requires the .NET 10 SDK):

```powershell
dotnet test
dotnet publish src/Portlotse.App -c Release -r win-x64 -p:Platform=x64 --self-contained -o out
out\Portlotse.exe --demo
```

Linux/macOS (platform-independent core and its tests only):

```bash
dotnet build Portlotse.Linux.slnf
dotnet test Portlotse.Linux.slnf
```

Releases are created with [release-please](https://github.com/googleapis/release-please): it keeps a pull request with the next version and changelog, and merging that pull request publishes the release.

## License

MIT – see [LICENSE](LICENSE).

The glyph in the app icon is "USB Stick" from [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons), © 2020 Microsoft Corporation, MIT License. The vendor names come from [The USB ID Repository](https://linux-usb.sourceforge.net/usb-ids.html) (`usb.ids`), © Stephen J. Gowdy and contributors, used under the 3-clause BSD License. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
