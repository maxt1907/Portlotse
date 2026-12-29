# usbipd-win CLI reference, derived from source

This document was read from the usbipd-win source code. Facts confirmed by the real captures in
`real/` (usbipd-win 5.3.0, Windows 11) are marked **(confirmed)**. Inferences that are not literally in the source are
marked **(inferred)**. Unresolved points are listed under [Open questions](#open-questions).

## Source

| Item | Value |
|---|---|
| Repository | https://github.com/dorssel/usbipd-win |
| Tag | `v5.3.0` (latest stable 5.x tag at the time of writing; no later tag exists) |
| Commit | `aa3db8b82c4cb5071fd31bc54211606c70886912` (lightweight tag, commit date 2025-10-05) |
| Target framework | `net9.0`, NativeAOT (`PublishAot=true`), `InvariantGlobalization=true` (`Directory.Build.props`, `Usbipd/Usbipd.csproj`) |
| Command line parser | `System.CommandLine` `2.0.0-rc.1.25451.107` (`Directory.Packages.props:14`), built from `dotnet/dotnet` commit `2db1f5ee2bdda2e8d873769325fabede32e420e0` |
| Version tooling | `Dorssel.GitVersion.MsBuild` 1.1.1 (wrapper around GitVersion) |

All paths below are relative to the repository root at that commit. Permalink base:
`https://github.com/dorssel/usbipd-win/blob/aa3db8b82c4cb5071fd31bc54211606c70886912/`

## 1. `usbipd state`: JSON schema

### How it is produced

`Usbipd/CommandHandlersCli.cs:442-475` (`ICommandHandlers.State`):

- `console.SetError(TextWriter.Null)` (line 444): **stderr is silenced**, so `state` never prints
  `usbipd: error/warning/info` lines.
- Devices come from `UsbDevice.GetAll()`, **ordered by `InstanceId`** (line 447).
- Serialized with the source-generated `StateSerializerContext` (`Usbipd/StateSerializerContext.cs:10-13`,
  no `[JsonSourceGenerationOptions]`) and these options (lines 466-470):
  - `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping` → `&`, `'`, non-ASCII characters are written
    literally; `\` and `"` are still escaped (`\\`, `\"`).
  - `WriteIndented = true` → 2-space indentation (System.Text.Json default).
  - No naming policy → **PascalCase property names** exactly as the C# property names.
  - No `DefaultIgnoreCondition` → **`null` values are written**, not omitted.
- Written with `console.Out.WriteAsync(json)` (line 473): **no trailing newline**.
- Exit code: always `0` (`Success`) from the handler itself.

The expected serialization is pinned by the upstream unit test
`UnitTests/Automation_Tests.cs:24-47` (`State_Serialize`), which shows a fully populated device and
a default device (with `null`s and empty strings).

### Root object: `State`

`Usbipd.Automation/State.cs:17-42`

| Property | JSON type | Nullable | Notes |
|---|---|---|---|
| `Devices` | array of `Device` | no | Empty array `[]` when there are no devices. |

### `Device`

`Usbipd.Automation/Device.cs:18-124`. Properties appear in this order because of `[JsonPropertyOrder]`:

| # | Property | JSON type | Nullable | Source | Meaning |
|---|---|---|---|---|---|
| 1 | `BusId` | string | yes | `Device.cs:61-76`, `BusId.cs`, `JsonConverterBusId.cs` | `"<bus>-<port>"` (both 1..99, no leading zeros, regex `^([1-9][0-9]*)-([1-9][0-9]*)$`, `BusId.cs:78-98`), **or the literal string `"IncompatibleHub"`** (`BusId.cs:62-72`), or `null` when the device is not connected. |
| 2 | `ClientIPAddress` | string | yes | `Device.cs:92-108`, `JsonConverterIPAddress.cs` | `IPAddress.ToString()` of the client the device is attached to; `null` if not attached. |
| 3 | `Description` | string | no | `Device.cs:47-52` | Never `null` (defaults to `""`). For connected unbound devices: Windows device name (`WindowsDevice.cs:114-179`), falling back to `"Unknown device"` (`WindowsDevice.cs:111`). Composite devices: child names joined with `", "`. For bound devices: the description stored in the registry at bind time (`UsbipdRegistry.cs:222-226`). Localized by Windows, may contain non-ASCII. |
| 4 | `InstanceId` | string | no | `Device.cs:35-40` | PnP device instance ID, normalized to upper case (`WindowsDevice.cs:31`, `UsbipdRegistry.cs:216`). |
| 5 | `IsForced` | boolean | no | `Device.cs:54-59` | `true` if the device currently has the VBoxUSB driver forced (`bind --force`). Always `false` for persisted devices that no longer exist in Windows (`UsbipdRegistry.cs:267-276`). |
| 6 | `PersistedGuid` | string (GUID) | yes | `Device.cs:78-83` | Registry GUID of a bound ("shared") device; `null` if not bound. System.Text.Json writes GUIDs in `D` format, lower case (see `Automation_Tests.cs:33`). |
| 7 | `StubInstanceId` | string | yes | `Device.cs:85-90` | Instance ID of the VBoxUSB stub device that replaces the original while attached (`ConnectedClient.cs:247-248`). Only set when attached. The stub has hardware ID `VID_80EE&PID_CAFE` (`Drivers/x64/VBoxUSB.inf:59`, read by `DriverDetails.cs`). |

Not serialized (`[JsonIgnore]`): `HardwareId`, `IsBound`, `IsConnected`, `IsAttached` (`Device.cs:42-45, 110-123`).
Their definitions are the canonical way to derive state:

```text
IsBound     = PersistedGuid != null     (Device.cs:113)
IsConnected = BusId != null             (Device.cs:118)
IsAttached  = ClientIPAddress != null   (Device.cs:123)
HardwareId  = regex VID_([0-9a-fA-F]{4})&PID_([0-9a-fA-F]{4})([^0-9a-fA-F]|$) on InstanceId, case-insensitive (VidPid.cs:64-85)
```

There is **no timestamp** either: the seven properties above are complete, so `state` does not tell when a device was
last connected or bound. Portlotse records that itself (`LastSeenStore`).

There is **no enum** in the JSON. The textual states shown by `usbipd list`
(`CommandHandlersCli.cs:125-128`) map as follows; Portlotse should derive them the same way:

| `list` STATE | Condition |
|---|---|
| `Attached` | `ClientIPAddress != null` |
| `Shared (forced)` | `PersistedGuid != null && IsForced` |
| `Shared` | `PersistedGuid != null` |
| `Incompatible hub` | `BusId == "IncompatibleHub"` |
| `Allowed` | not bound, but a policy rule allows auto-bind (**not visible in `state`**) |
| `Not shared` | otherwise |
| (Persisted section) | `BusId == null && PersistedGuid != null` |

### Which devices appear

`Usbipd/UsbDevice.cs:26-51` and `Usbipd/UsbipdRegistry.cs:189-280`:

1. All bound (persisted) devices from the registry:
   - attached (only if the service is running, `UsbipdRegistry.cs:201,231-254`): `BusId`, `ClientIPAddress`, `StubInstanceId` from the volatile `Attached` registry key;
   - not attached: `BusId` = current bus ID if present, else `null`; `ClientIPAddress` and `StubInstanceId` = `null`;
   - no longer existing in Windows: `BusId` = `null`, `IsForced` = `false`.
2. All connected non-hub, non-stub USB devices that are not bound: `PersistedGuid`, `ClientIPAddress`,
   `StubInstanceId` = `null`; `BusId` may be `"IncompatibleHub"`.

### Encoding and line endings

- `Console.OutputEncoding = UTF8` (`Program.cs:161-168`).
- Line endings of indented JSON follow `JsonSerializerOptions.NewLine`, which defaults to
  `Environment.NewLine` → `\r\n` on Windows.
- **(confirmed)** by `real/state-raw.json` and `real/version-raw.txt` (raw bytes, cmd redirection): UTF-8 without a BOM,
  CRLF line endings. `state` ends right after the closing `}`, `--version` ends with CRLF.

## 2. Commands and options

Defined in `Usbipd/Program.cs:207-762`. Every command also accepts the help option.
Admin requirement = whether the CLI handler calls `CheckWriteAccess` (`ConsoleTools.cs:291-299`), which fails with
exit code `3` unless the registry key `HKLM\SOFTWARE\usbipd-win` can be opened writable (`UsbipdRegistry.cs:33-47, 282`).
The executable itself is `asInvoker` (`Usbipd/app.manifest:12`): it never elevates on its own.

### Global options (root command)

Added by `System.CommandLine` `RootCommand` (`RootCommand.cs:27-28` in System.CommandLine):

| Option | Aliases | Notes |
|---|---|---|
| `--help` | `-h`, `/h`, `-?`, `/?` | Custom action prepends `usbipd-win <MAJOR.MINOR.PATCH>` and an empty line (`Program.cs:173-205`). |
| `--version` | – | Prints the assembly informational version, see [section 5](#5-usbipd---version). Cannot be combined with other arguments. |

Hidden commands: `wsl` (removed, always fails with exit code 2, `Program.cs:706-732`), `installer` (used by the MSI, `Program.cs:733-762`).

### `attach` (`Program.cs:214-322`, handlers `CommandHandlersCli.cs:349-388`, `Wsl.cs:218-576`)

| Option | Alias | Argument | Notes |
|---|---|---|---|
| `--busid` | `-b` | `BUSID` | Must be a compatible bus ID (`IncompatibleHub` rejected at parse time, `Program.cs:33-40`). |
| `--hardware-id` | `-i` | `VID:PID` | Exactly 4 hex digits each (`VidPid.cs:35-51`). Must match exactly one connected device. |
| `--wsl` | `-w` | `[DISTRIBUTION]` (optional) | **Required.** Distribution name is deprecated (info message, `Wsl.cs:261-262`). |
| `--host-ip` | `-o` | `IPADDRESS` | Override the host address WSL connects back to. |
| `--auto-attach` | `-a` | – | Runs an endless re-attach loop inside WSL (`Wsl.cs:564-573`); the command does not return until cancelled. |
| `--unplugged` | `-u` | – | Requires `--auto-attach` and `--busid` (`Program.cs:306`). |

- Exactly one of `--busid` / `--hardware-id` (`Program.cs:305`).
- Admin: **no**. Device must be bound, or allowed by an AutoBind policy (`CommandHandlersCli.cs:364-368`).
- Requires the service and VBoxUsbMon driver to be running (`ConsoleTools.cs:216-252`, called with `error: true`).
- Output of the Linux `usbip` tool is written to **stdout** prefixed with `WSL ` (`Wsl.cs:535-551`).

### `bind` (`Program.cs:323-380`, handlers `CommandHandlersCli.cs:153-209`)

| Option | Alias | Argument | Notes |
|---|---|---|---|
| `--busid` | `-b` | `BUSID` | |
| `--hardware-id` | `-i` | `VID:PID` | Must match exactly one connected device. |
| `--force` | `-f` | – | Forces the VBoxUSB driver; the host cannot use the device; may require reboot. |

- Exactly one of `--busid` / `--hardware-id`.
- Admin: **yes**, except for the no-op case "already shared" (checked before `CheckWriteAccess`,
  `CommandHandlersCli.cs:161-174`). "No such device" is also reported before the admin check.
- May emit warnings: incompatible USB filter (`ConsoleTools.cs:270-284`), reboot required (`ConsoleTools.cs:286-289`),
  server not running (`CheckAndReportServerRunning(false)`, warning only).

### `detach` (`Program.cs:381-435`, handlers `CommandHandlersCli.cs:390-440`)

| Option | Alias | Argument | Notes |
|---|---|---|---|
| `--all` | `-a` | – | Detach all devices. |
| `--busid` | `-b` | `BUSID` | |
| `--hardware-id` | `-i` | `VID:PID` | Detaches **all** connected devices with this VID:PID. |

- Exactly one of the three.
- Admin: **no** `CheckWriteAccess`. Detach deletes the volatile `Attached` registry key, whose ACL grants
  `Delete` to the console-logon and interactive SIDs (`UsbipdRegistry.cs:119-145, 157-161`).
- Not attached → info message, exit `0`.

### `unbind` (`Program.cs:636-705`, handlers `CommandHandlersCli.cs:211-347`)

| Option | Alias | Argument | Notes |
|---|---|---|---|
| `--all` | `-a` | – | Also removes stale registry entries and stub drivers. |
| `--busid` | `-b` | `BUSID` | |
| `--guid` | `-g` | `GUID` | For persisted (disconnected) devices. |
| `--hardware-id` | `-i` | `VID:PID` | All devices (connected or persisted) with this VID:PID. |

- Exactly one of the four.
- Admin: **yes**. With `--busid`, "no such device" and "already not shared" (exit `0`) are checked first
  (`CommandHandlersCli.cs:213-228`). If the device is attached, it is detached immediately.

### `list` (`Program.cs:447-468`, handler `CommandHandlersCli.cs:116-151`)

| Option | Alias | Notes |
|---|---|---|
| `--usbids` | `-u` | Use the bundled Linux `usb.ids` database for descriptions. |

Admin: no. Human-readable table; **do not parse** (AGENTS.md). Also prints server warnings and filter warnings.

### `state` (`Program.cs:625-635`, handler `CommandHandlersCli.cs:442-475`)

No options (stray arguments → parse error, exit `2`, `UnitTests/Parse_state_Tests.cs:46-50`). Admin: no. See section 1.

### `policy` (`Program.cs:469-598`, handlers `CommandHandlersCli.cs:477-549`)

| Subcommand | Options | Admin |
|---|---|---|
| `policy add` | `--effect`/`-e` `Allow\|Deny` (required), `--operation`/`-o` `AutoBind` (required, the only value), `--busid`/`-b`, `--hardware-id`/`-i` (at least one of the two) | yes (duplicate check first, `CommandHandlersCli.cs:479-488`) |
| `policy list` | – | no |
| `policy remove` | `--all`/`-a` or `--guid`/`-g` `GUID` (exactly one) | yes |

Enums: `PolicyRuleEffect { Allow, Deny }` (`Usbipd/PolicyRuleEffect.cs`), `PolicyRuleOperation { AutoBind }` (`Usbipd/PolicyRuleOperation.cs`).
A device is auto-bind-allowed if any `Allow` rule matches and no `Deny` rule matches (`Usbipd/Policy.cs:14-24`).

### Other commands

`license` (no admin), `server` (debugging; runs the server on the console).

## 3. Exit codes

`Usbipd/ExitCode.cs:7-14`, mapping in `Program.cs:764-796`:

| Code | Name | When |
|---|---|---|
| 0 | `Success` | Success, including no-ops reported as `info` (already shared/not shared/not attached). `--help`, `--version`. |
| 1 | `Failure` | Any `usbipd: error:` reported by a handler. |
| 2 | `ParseError` | Any command line parse/validation error (System.CommandLine returns 1; usbipd rewrites it to 2, `Program.cs:774-778`). Also the removed `wsl` command. |
| 3 | `AccessDenied` | `CheckWriteAccess` failed (not elevated). |
| 4 | `Canceled` | Ctrl+C / cancellation / exit codes 130 or 143; prints `usbipd: info: Canceled.` |

Unknown exit codes throw `UnexpectedResultException` (`Program.cs:785`); `EnableDefaultExceptionHandler = false` (`Program.cs:772`),
so unhandled exceptions crash the process (**(inferred)**: non-standard exit code, .NET crash text on stderr).

## 4. Message format

### usbipd's own messages

`Usbipd/ConsoleTools.cs:129-184`:

```text
<FriendlyName>: <level>: <text ending with a period>
```

- Written with `Console.Error.WriteLine` → **stderr**, one line per message.
- `<FriendlyName>` = `AppDomain.CurrentDomain.FriendlyName`; `AssemblyName` is `usbipd` (`Usbipd.csproj`), so `usbipd` **(inferred, see open questions)**.
- `<level>` ∈ `error`, `warning`, `info`.
- `EnforceFinalPeriod`: trailing whitespace trimmed, a `.` appended if missing (`ConsoleTools.cs:129-133`).
- Colored (red/yellow/dark gray) only when stderr is not redirected.
- `usbipd state` suppresses all of these (section 1).

### Parse errors (System.CommandLine)

`ParseErrorAction` (System.CommandLine `Invocation/ParseErrorAction.cs`): typo suggestions to stdout, then each
error message on its own line to **stderr without any prefix**, then an empty line, then the help text to stdout. Exit code `2`.

Messages used by usbipd (`Program.cs:25-102`) and System.CommandLine (`Properties/Resources.resx`):

| Message | Source |
|---|---|
| `Cannot parse argument '{value}' for option '{option}' as expected type 'T'.` | `Program.cs:25-31`. Note: `nameof(T)` evaluates to the literal `T`, not the type name. `{option}` is e.g. `--busid`. |
| `Exactly one of the options '--busid' or '--hardware-id' is required.` | `Program.cs:69-78` (3+ options: `'a', 'b', or 'c'`) |
| `At least one of the options '--busid' or '--hardware-id' is required.` | `Program.cs:80-89` |
| `Option '--unplugged' requires '--auto-attach' and '--busid'.` | `Program.cs:91-102` |
| `Option '{0}' is required.` | System.CommandLine `RequiredOptionWasNotProvided` |
| `Unrecognized command or argument '{0}'.` | System.CommandLine `UnrecognizedCommandOrArgument` |
| `{0} option cannot be combined with other arguments.` | System.CommandLine `VersionOptionCannotBeCombinedWithOtherArguments` |

### Catalogue of handler messages

`{busid}` = `BusId.ToString()` (`1-3`, or empty for a persisted device); `{vidpid}` = `VidPid.ToString()`, **lower-case** `xxxx:xxxx` (`VidPid.cs:30-33`); `{guid}` = `D` format.

| Level | Text | Source | Exit |
|---|---|---|---|
| error | `There is no device with busid '{busid}'.` | `CommandHandlersCli.cs:158, 216, 357, 415` | 1 |
| error | `There is no device with guid '{guid}'.` | `CommandHandlersCli.cs:297` | 1 |
| error | `No devices found with hardware-id '{vidpid}'.` | `CommandHandlersCli.cs:47` | 1 |
| error | `Multiple devices with hardware-id '{vidpid}' were found; disambiguate by using '--busid'.` | `CommandHandlersCli.cs:66` | 1 |
| error | `Manipulating the USBIP stub devices is not supported; use the original device VID:PID.` | `ConsoleTools.cs:305` | 1 |
| error | `Access denied; this operation requires administrator privileges.` | `ConsoleTools.cs:295` | 3 |
| error | `Device is not shared; run 'usbipd bind --busid {busid}' as administrator first.` | `CommandHandlersCli.cs:366` | 1 |
| error | `Device with busid '{busid}' is already attached to a client.` | `CommandHandlersCli.cs:372` | 1 |
| error | `Failed to detach device with busid '{busid}'.` | `CommandHandlersCli.cs:403` | 1 |
| error | `Failed to detach one or more devices.` | `CommandHandlersCli.cs:436` | 1 |
| error | `Not all drivers could be restored.` | `CommandHandlersCli.cs:283, 340` | 0 (!) |
| error | `Policy rule already exists with guid '{guid}'.` | `CommandHandlersCli.cs:481` | 1 |
| error | `There is no policy rule with guid '{guid}'.` | `CommandHandlersCli.cs:527` | 1 |
| error/warning | `The VBoxUsbMon driver is not correctly installed; a repair or re-install of this software should fix that.` | `ConsoleTools.cs:231` | 1 for attach |
| error/warning | `The service is currently not running; a reboot should fix that.` | `ConsoleTools.cs:236` | 1 for attach |
| error/warning | `The VBoxUsbMon driver is currently not running; a reboot should fix that.` | `ConsoleTools.cs:242` | 1 for attach |
| error/warning | `VBoxUsbMon version {major}.{minor} is not supported; a repair or re-install of this software may fix that.` | `ConsoleTools.cs:248` | 1 for attach |
| error | `WSL support was not installed; reinstall this application with the WSL feature enabled.` | `Wsl.cs:224` | 1 |
| error | `Option '--wsl' requires that this software is installed on a local drive.` | `Wsl.cs:229` | 1 |
| error | `Windows Subsystem for Linux version 2 is not available. See https://learn.microsoft.com/windows/wsl/install.` | `Wsl.cs:254` | 1 |
| error | `The WSL distribution '{name}' does not exist. Learn how to list all installed distributions at https://learn.microsoft.com/windows/wsl/basic-commands#install.` | `Wsl.cs:267-268` | 1 |
| error | `The selected WSL distribution is using WSL 1, but WSL 2 is required. Learn how to upgrade at https://learn.microsoft.com/windows/wsl/basic-commands#set-wsl-version-to-1-or-2.` | `Wsl.cs:276` | 1 |
| error | `The selected WSL distribution is using unsupported WSL {n}, but WSL 2 is required.` | `Wsl.cs:282` | 1 |
| error | `The selected WSL distribution is not running. Keep a command prompt to the distribution open to leave it running.` | `Wsl.cs:294` | 1 |
| error | `There are no WSL distributions installed. Learn how to install one at https://learn.microsoft.com/windows/wsl/basic-commands#install.` | `Wsl.cs:307` | 1 |
| error | `This program only works with WSL 2 distributions. Learn how to upgrade at https://learn.microsoft.com/windows/wsl/basic-commands#set-wsl-version-to-1-or-2.` | `Wsl.cs:314` | 1 |
| error | `There is no WSL 2 distribution running; keep a command prompt to a WSL 2 distribution open to leave it running.` | `Wsl.cs:321` | 1 |
| error | `WSL kernel is not USBIP capable; update with 'wsl --update'.` | `Wsl.cs:352` | 1 |
| error | `The 'modprobe' command is unavailable; ensure that the package providing it is installed for this distribution.` | `Wsl.cs:362` | 1 |
| error | `Loading vhci_hcd failed; update with 'wsl --update'.` | `Wsl.cs:367` | 1 |
| error | `Mounting '{path}' within WSL failed.` | `Wsl.cs:390` | 1 |
| error | `Unable to run 'usbip' client tool. Please report this at https://github.com/dorssel/usbipd-win/issues.` | `Wsl.cs:400` | 1 |
| error | `Networking mode '{mode}' is not supported.` | `Wsl.cs:424` | 1 |
| error | `Unable to determine host address.` | `Wsl.cs:461` | 1 |
| error | `Failed to attach device with busid '{busid}'.` | `Wsl.cs:560` | 1 |
| error | `The 'wsl' subcommand has been removed. Learn about the new syntax at https://learn.microsoft.com/windows/wsl/connect-usb#attach-a-usb-device.` | `Program.cs:728` | 2 |
| warning | `USB filter '{filter}' is known to be incompatible with this software; 'bind --force' will be required.` | `ConsoleTools.cs:277` | – |
| warning | `Unknown USB filter '{filter}' may be incompatible with this software; 'bind --force' may be required.` | `ConsoleTools.cs:281` | – |
| warning | `A reboot may be required before the changes take effect.` | `ConsoleTools.cs:288` | – |
| warning | `Ignoring device with hardware-id '{vidpid}' connected to an incompatible hub.` | `CommandHandlersCli.cs:31` | – |
| warning | `Unable to determine networking mode, assuming 'nat'.` | `Wsl.cs:418` | – |
| warning | `A group policy blocks all incoming connections for the public network profile, which includes WSL.` | `Wsl.cs:43` | – |
| warning | `A group policy blocks the 'usbipd' firewall rule for the public network profile, which includes WSL.` | `Wsl.cs:47` | – |
| warning | `A group policy blocks all incoming connections for the standard network profile, which includes WSL.` | `Wsl.cs:59` | – |
| warning | `Windows Firewall is configured to block all incoming connections for the public network profile, which includes WSL.` | `Wsl.cs:71` | – |
| warning | `A firewall appears to be blocking the connection; ensure TCP port 3240 is allowed.` | `Wsl.cs:523` (port = `USBIP_PORT`, `Interop/UsbIp.cs`) | – |
| warning | `The device appears to be used by Windows; stop the software using the device, or bind the device using the '--force' option.` | `Wsl.cs:548-549` (when usbip output contains `Device busy`) | – |
| info | `Device with hardware-id '{vidpid}' found at busid '{busid}'.` | `CommandHandlersCli.cs:35` | – |
| info | `Persisted device with hardware-id '{vidpid}' found at guid '{guid}'.` | `CommandHandlersCli.cs:41` | – |
| info | `Device with busid '{busid}' was already shared.` | `CommandHandlersCli.cs:164` | 0 |
| info | `Device with busid '{busid}' was already not shared.` | `CommandHandlersCli.cs:222` | 0 |
| info | `Device with busid '{busid}' was already not attached.` | `CommandHandlersCli.cs:398` | 0 |
| info | `Policy rule created with guid '{guid}'.` | `CommandHandlersCli.cs:491` | 0 |
| info | `Selecting a specific distribution is no longer required. Please file an issue if you believe that the default selection mechanism is not working for you.` | `Wsl.cs:261-262` | – |
| info | `Using WSL distribution '{name}' to attach; the device will be available in all WSL 2 distributions.` | `Wsl.cs:337` | – |
| info | `Loading vhci_hcd module.` | `Wsl.cs:355` | – |
| info | `Detected networking mode '{mode}'.` | `Wsl.cs:413` | – |
| info | `Using IP address {ip} to reach the host.` | `Wsl.cs:465` | – |
| info | `Firewall check not possible with this distribution (no bash, or wrong version of bash).` | `Wsl.cs:505` | – |
| info | `Starting endless attach loop; press Ctrl+C to quit.` | `Wsl.cs:566` | – |
| info | `Canceled.` | `Program.cs:782, 789, 794` | 4 |

Order of attach checks for `--busid` without a distribution (`CommandHandlersCli.cs:349-380`, `Wsl.cs:218-576`):
device exists → bound or policy-allowed → not already attached → server/driver running → WSL feature installed →
local drive → WSL present → ≥1 distribution → ≥1 WSL 2 distribution → ≥1 WSL 2 running → info "Using WSL distribution" →
kernel USB/IP support → mount → `usbip` runnable → networking mode / host IP → firewall heuristic (warnings only) → `usbip attach`.

## 5. `usbipd --version`

- The root `--help` output starts with `usbipd-win {GitVersionInformation.MajorMinorPatch}` (`Program.cs:180`,
  `Product` = `usbipd-win` from `Directory.Build.props`).
- `--version` is System.CommandLine's `VersionOption` (`VersionOption.cs:64-88`): it prints
  `AssemblyInformationalVersionAttribute.InformationalVersion` **verbatim** followed by a newline, exit code `0`.
- The informational version is set by `Dorssel.GitVersion.MsBuild` from GitVersion's `InformationalVersion`
  (package `build/Dorssel.GitVersion.MsBuild.targets:54,70`). In GitVersion 6.3 this is
  `{SemVer}+{FullBuildMetaData}` with `FullBuildMetaData` = `[{CommitsSinceTag}.]Branch.{branch}.Sha.{sha}`
  (GitVersion `SemanticVersion.cs:295-300`, `SemanticVersionBuildMetaData.cs:94`).
- Release build 5.3.0 **(confirmed)**, `real/version.txt`:
  `5.3.0-54+Branch.master.Sha.aa3db8b82c4cb5071fd31bc54211606c70886912.aa3db8b82c4cb5071fd31bc54211606c70886912`.
  So even a release carries a prerelease-like suffix (`-54`), and the SHA appears twice (probably appended again by the
  .NET SDK, **(inferred)**). A parser must take the leading `MAJOR.MINOR.PATCH` and ignore any `-prerelease` and
  `+metadata` suffix; treating `-54` as a prerelease that is older than 5.3.0 would be wrong.

## Fixtures in this folder

Real captures (`real/`), serial numbers anonymized as `TESTSERIALnn`. The `-raw` files hold the bytes as usbipd wrote them
(cmd redirection); the others were made with Windows PowerShell (`Out-File`), which re-encodes the output:

| File | Command | Content |
|---|---|---|
| `real/state-raw.json` | `usbipd state` | the same devices as `state.json`, byte-exact |
| `real/version-raw.txt` | `usbipd --version` | section 5, byte-exact |
| `real/state.json` | `usbipd state` | 17 connected devices, one of them attached; composite devices, German names |
| `real/version.txt` | `usbipd --version` | section 5 |

`RealFixtureTests` compares them with the synthetic state: same properties, order, types and indentation. The only
difference was the version string; the synthetic `version.txt` was replaced by the real one. The synthetic states stay for
what the capture does not contain: persisted (disconnected), forced and incompatible-hub devices.

All other fixtures are **synthetic** (see `README.md`). Byte format: UTF-8 without BOM, CRLF line endings
(protected by `.gitattributes`), `state-*.json` without trailing newline.

| File | Command | Exit | Stream | Source of the text |
|---|---|---|---|---|
| `state-empty.json` | `usbipd state` | 0 | stdout | section 1 |
| `state-mixed.json` | `usbipd state` | 0 | stdout | section 1 |
| `errors/no-device-busid.txt` | `attach/bind/unbind/detach --busid 9-9` | 1 | stderr | `CommandHandlersCli.cs:158` |
| `errors/attach-not-shared.txt` | `attach --wsl --busid 1-2` | 1 | stderr | `CommandHandlersCli.cs:366` |
| `errors/attach-already-attached.txt` | `attach --wsl --busid 1-4` | 1 | stderr | `CommandHandlersCli.cs:372` |
| `errors/attach-service-not-running.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `ConsoleTools.cs:236` |
| `errors/attach-wsl-not-available.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:254` |
| `errors/attach-no-distributions.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:307` |
| `errors/attach-no-wsl2-distribution.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:314` |
| `errors/attach-no-wsl2-running.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:321` |
| `errors/attach-kernel-not-capable.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:337, 352` |
| `errors/attach-firewall.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:337, 413, 465, 523, 560` |
| `errors/attach-device-busy.txt` | `attach --wsl --busid 1-3` | 1 | stderr | `Wsl.cs:337, 413, 465, 548, 560` |
| `errors/attach-success.txt` | `attach --wsl --busid 1-3` | 0 | stderr | `Wsl.cs:337, 413, 465` |
| `errors/access-denied.txt` | `bind/unbind/policy add/remove` not elevated | 3 | stderr | `ConsoleTools.cs:295` |
| `errors/bind-already-shared.txt` | `bind --busid 1-3` | 0 | stderr | `CommandHandlersCli.cs:164` |
| `errors/unbind-already-not-shared.txt` | `unbind --busid 1-2` | 0 | stderr | `CommandHandlersCli.cs:222` |
| `errors/detach-already-not-attached.txt` | `detach --busid 1-3` | 0 | stderr | `CommandHandlersCli.cs:398` |
| `errors/hardware-id-not-found.txt` | `bind/attach/detach --hardware-id 1234:5678` | 1 | stderr | `CommandHandlersCli.cs:47` |
| `errors/hardware-id-multiple.txt` | `bind/attach --hardware-id 1a86:7523` | 1 | stderr | `CommandHandlersCli.cs:35, 66` |
| `errors/canceled.txt` | any, cancelled | 4 | stderr | `Program.cs:782` |
| `errors/parse-error-busid.txt` | `bind --busid abc` | 2 | stderr (+ help on stdout) | `Program.cs:25-31` |
| `errors/parse-error-wsl-required.txt` | `attach --busid 1-3` | 2 | stderr (+ help on stdout) | System.CommandLine `RequiredOptionWasNotProvided` |

The fixtures only contain usbipd's own lines. The `WSL ...` lines from the Linux `usbip` tool go to stdout and are not
modelled, because their text comes from a prebuilt binary (`Usbipd/WSL/*/usbip`), not from source in this repository.

## Open questions

Answered by the real captures are 2, 3, 4 and 8, and in part 6 and 7. The rest still needs real output:

1. **Message prefix:** Is `AppDomain.CurrentDomain.FriendlyName` really `usbipd` for the NativeAOT build
   (vs. e.g. `usbipd.exe`)? The parser should accept any `<name>: error: ` prefix.
2. ~~**Exact `--version` string**~~ **Answered**, see [section 5](#5-usbipd---version).
3. ~~**Line endings / BOM**~~ **Answered**, see [Encoding and line endings](#encoding-and-line-endings). The BOM and the garbled
   umlauts in `real/state.json` come from PowerShell: `Out-File` adds a BOM, and "ä" (`C3 A4`) was decoded with the OEM code
   page as `├ñ`. Portlotse reads the pipe itself as UTF-8; `RealFixtureTests` runs the raw bytes through `ProcessRunner`.
   Parsers still accept LF and a BOM.
4. ~~**Serial number**~~ **Answered.** `state` has no serial field, but the third segment of `InstanceId` is the serial
   number unless it contains `&` (`C&3AD52A0&0&4`, `5&2E5ADBDC&0&10`), which marks an ID generated by Windows.
5. **Client IP in mirrored networking mode:** does `ClientIPAddress` become `127.0.0.1` (or an IPv6 address)? Only the
   `--host-ip` direction is visible in source.
6. **`StubInstanceId` format:** **Partly answered.** For a device with a serial number the suffix after
   `USB\VID_80EE&PID_CAFE\` is that serial number. For devices without one it is still unknown; the fixture value is fake.
7. **Composite device descriptions:** **Partly answered.** Names are localized and joined with `", "` as expected
   (`LIGHTSPEED Receiver, USB-Eingabegerät`); several identical devices get a `#2`, `#3` suffix. Not every name of a
   composite device needs to show what it is (`USB2 Controller Hub, USB-Eingabegerät`).
8. ~~**Ordering**~~ **Answered:** ordinal by `InstanceId` in the capture. Portlotse must not rely on order anyway.
9. **`usbipd` without arguments:** System.CommandLine behaviour for a root command without an action (expected: parse
   error "Required command was not provided." + help, exit 2) was not verified.
10. **Unhandled exceptions:** actual exit code and stderr text when usbipd crashes (e.g. `UnexpectedResultException`).
11. **`attach --auto-attach`:** returns exit code `0` after the loop ends (`Wsl.cs:568-575`) even on failure; Portlotse
    should not use it with a timeout. Confirm behaviour on cancellation.
