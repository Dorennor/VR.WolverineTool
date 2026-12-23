# Wolverine Tool

Profiles, calibration and settings for the **Razer Wolverine V3 Pro** on Windows, without Razer's software. It replaces
"Razer Controller Setup for Xbox" and, for this controller, Razer Synapse.

Works in both modes of the controller, on the cable or the HyperSpeed dongle. The four profiles stored in the controller are
the same in both modes.

> An unofficial project, not made or supported by Razer or Microsoft. Use it at your own risk.

## What it does

- **Profile library**: every profile is a file on your PC. The controller only holds copies, so nothing is lost when it is
  reset or a slot is overwritten. Search, duplicate, assign to the four slots, write, read back.
- **Extra buttons M1-M6**: controller buttons and clutch (sensitivity while held); in PC mode also keyboard keys with
  modifiers, media keys and mouse buttons.
- **Triggers, sticks, vibration, lighting, sleep timer, polling rate** (250 Hz, or 1000 Hz on the cable).
- **Calibration and test**: input tester, stick calibration with a backup of the factory values.
- **Safe reads and writes**: a slot counts as read only when two reads agree, every write is read back and compared, and the
  controller's state is saved before each write. Only a fixed list of settings commands is ever sent: no resets, no firmware.
- **Backups** of all profiles, automatic if you like. **Updates** from this page, one click.
- English and Ukrainian, light and dark.

It never updates the controller's firmware. It only tells you when Razer has a newer one and opens Razer's page.

## Install

1. Download `WolverineToolSetup-<version>.exe` from [Releases](../../releases) and run it. Nothing else is needed.
2. Close Razer's own apps while you use Wolverine Tool.

Versions up to 0.9.1 are replaced by the installer; profiles and settings stay.

Your data is in `Documents\Wolverine Tool`, separate from the program; uninstalling doesn't touch it. The app connects to the
internet only to look for new versions of itself (GitHub, can be turned off) and of the controller's firmware (Razer).

## Good to know

- In **Xbox mode** Windows lets only the app in front talk to the controller, so Wolverine Tool pauses in the background.
  A read or write that was running goes on when you come back. PC mode has no such limit.
- Profile names: up to 24 Latin characters, 22 when written in Xbox mode.
- The controller's own name can be read and changed in Xbox mode only.
- Only M1-M6 can be remapped: the firmware has no mapping for the other buttons.
- On the dongle the controller always runs at 250 Hz.
- The battery value comes from the voltage: it drifts a little and reads high while charging.
- Razer's Synapse installer that pops up in PC mode comes from Windows Update, not from this app:
  [how to stop it](docs/razer-app-reference.md#14-the-synapse-installer-that-comes-back-by-itself-removed-2026-12-23).
- Tested with controller firmware 2.4.0.0, radio 2.0.2.0, dongle 2.0.3.0.

## For developers

.NET 10, WPF, no dependencies besides `Microsoft.Extensions.DependencyInjection`.

```
src/         the app: Services/Device (HID and GIP transports, protocol, session), Models, Views, Localization
tests/       NUnit tests; the protocol runs against a fake controller, no hardware needed
tools/       GipProbe (Xbox mode), RzProbe (PC mode): read-only probes; razer-backup.ps1: saves profiles from Razer's app
installer/   Inno Setup script and Build-Installer.ps1
docs/        the controller's protocol in both modes, raw captures, notes about Razer's app: start with docs/README.md
```

- Build and check: `dotnet build VR.WolverineTool.slnx -p:Platform=x64 --no-incremental -p:EnforceCodeStyleInBuild=true`
- Test: `dotnet test VR.WolverineTool.slnx -p:Platform=x64`
- Installer: `powershell -ExecutionPolicy Bypass -File installer\Build-Installer.ps1` (needs Inno Setup). The version is in
  `Directory.Build.props`. A release is tagged `v<version>` and holds `WolverineToolSetup-<version>.exe`; the app finds it there.

## Licence

[Apache License 2.0](LICENSE). Credits and trademarks: [NOTICE](NOTICE), components:
[Third-Party-Licences.txt](Licenses/Third-Party-Licences.txt).

Special thanks to TheNathannator for
[describing Windows' Xbox controller driver](https://gist.github.com/TheNathannator/bcebc77e653f71e77634144940871596).
