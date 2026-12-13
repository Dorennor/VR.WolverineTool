# Wolverine Tool

A stable desktop replacement for Razer's "Razer Controller Setup for Xbox" app and Razer Synapse,
for the **Razer Wolverine V3 Pro** in both of its modes, on the cable or the HyperSpeed dongle:

- **Xbox mode** (PID `0x0A3F`) through Razer's own WinRT library;
- **PC mode** (PID `0x0A4C`) through the controller's HID configuration interface, with no Razer software at all
  (Synapse can be uninstalled: on-board settings keep working without it).

The controller keeps its four on-board profiles in both modes (the same slots), so a profile written in one mode is
there in the other.

## Why

Razer's app regularly wipes or renames on-board profiles. Root cause found in its logs and code:
connection sessions are sometimes "bad", reads silently return garbage (empty names,
brightness `-1`, empty mappings), and the app writes defaults back
(`setOBMProfileName(slot, "Profile N")`).

The underlying reason (verified): **Razer's library only talks to the controller while its
process owns the foreground window.** In the background, connecting stalls and every read
returns zeros. See `docs/razer-app-reference.md` §7a.

## What it does

### PC mode (no Razer software needed)

- Everything the Xbox-mode editor offers, read and written over the HID configuration interface (`MI_01&COL04`,
  feature report 4, Razer's packet format; whitelisted set commands only, every write read back). Protocol notes:
  `docs/pc-mode-protocol.md`.
- **M1–M6 bindings beyond controller buttons:** keyboard keys with modifiers (captured by pressing them), media keys
  (volume, mute, play/pause, next/previous) and mouse buttons (left, right, middle, back, forward, wheel up / down).
  These work in PC mode only; in Xbox mode such a binding does nothing.
- **Polling rate:** a controller-wide setting (250 Hz, or 1000 Hz on the cable) and one per profile: *Global* (the
  default: follows the controller-wide setting), 250 Hz or 1000 Hz. On the dongle the controller always runs at
  250 Hz, so 1000 Hz is shown greyed out there.
- **Cable or dongle:** both have the same USB id in PC mode; the dongle is recognised by its own firmware answering
  (shown as "2.4 GHz dongle · PC mode"). Plugging the cable in or out while the app runs is followed automatically.
- **Calibration & test window** in PC mode too (stick and trigger calibration, live input via XInput).
- **Vibration test** in the editor works in both modes; in PC mode it plays through XInput like a game's rumble, so the
  active slot's own strength applies on top.
- Profile names are written to the controller. The controller's own name can't be read or changed in PC mode: the app
  shows the name last read in Xbox mode.

### Both modes

- **Serial number** next to the firmware version, selectable, with a copy button.
- **Battery** with the charging state ("≈85%", "≈85%, charging", "full"). The controller estimates its charge from the
  voltage, so the value drifts by a few percent and reads high while charging (cable 99–100 %, the same battery on the
  dongle 84–90 %); it is shown rounded to 5 %, the exact value is in the tooltip and the log.
- Clicking a slot card opens its profile in the library for editing (replaces the old Edit button).

- **Library search** (Ctrl+F, Esc clears): case / punctuation-insensitive, words in any order, initials (`gow`,
  `rdr`), one typo per word, wrong keyboard layout (Ukrainian / Russian typed as Latin); the profile open in the editor
  stays visible. Slot profile pickers: typing letters opens the list and highlights the first match (same letter again
  → next), nothing is assigned until Enter / click.
- **Profile library as JSON files** — the files are the source of truth, the controller is a copy.
  One profile per slot (a profile can't sit in two slots); profiles are imported from the controller.
- **Safe reads and writes:** health check before any write; every slot is read until two consecutive
  **valid** reads agree; every write is verified by reading it back; snapshot on connect and before
  each write; write journal (`pending-write.json`) + atomic file writes, so a crash mid-write is
  detected and reported on the next start; warning banner for slots that look wrong.
- **Foreground-aware:** the controller is touched only while a window of the app is active;
  in the background the app pauses ("Paused while in the background") and resumes on return.
  Reads that fail within 30 s of the window losing focus are re-checked instead of marking the
  session bad. (A "focus gate" that blocked every call until the app was in front was tried and dropped:
  connects stalled far more often with it.)
- **Reconnect = app restart** in Xbox mode (Razer's library can't be re-created in-process; PC mode reconnects in place), but the restart keeps
  your place: window placement, selected profile, editor scroll, log panel and **unsaved edits** (as a
  draft). With unsaved edits it asks first (save and reconnect / reconnect without saving / cancel).
  Automatic reconnect is an option (⚙ → Connection), **off by default**.
- **Editor:** M1–M6 mapping with a controller picture that highlights the button being edited
  (it scales with the window); every target has an Xbox-style vector icon (colored A/B/X/Y,
  bumpers, triggers, sticks, D-pad, View/Menu, clutch, volume) and a hover tooltip explaining it;
  clutch sensitivity, triggers (mode, range, actuation, rapid trigger), sticks (deadzone,
  prevent double deadzone, circularity, ignore diagonals), vibration, lighting (static preset /
  custom colors, spectrum, brightness), sleep timer; reset to defaults.
- **Presence** (Plug and Play, independent of Razer's library): red "Controller not connected" when there is no
  `USB\VID_1532&PID_0A3F` / `PID_0A4C` device (no cable / dongle); red "Controller is turned off" when the device
  exists but the controller doesn't answer (Xbox mode: no game-controller child `USB\VID_045E&PID_02FF&IG_00`; PC mode:
  no configuration interface) — the cable powers the controller, so the USB device is there even while it sleeps; it is
  picked up automatically when it wakes. The mode is detected the same way, and switching modes is followed.
- **Controller sync:** active profile switched with the controller's hotkeys is picked up live
  (device notifications).
- **Calibration & test window:** input tester, stick calibration wizard (factory calibration is saved
  first and can be restored), vibration test. The V3 Pro has no trigger calibration.
- **Settings:** language (English / Українська / system), theme (system / light / dark), verbose logging, log retention in days (one file per day, 7 by default),
  data folder and backup folder (typed, pasted or picked; applied with Save); changing the data folder can
  **move** the data (copy → SHA-256 check of every file → the old copy is deleted after the restart, only files with
  an identical new copy; only the app's own folders, config.json stays) or copy it, backup / restore,
  "keep N backups" (0 = all), automatic backup on start every N days only when the data changed,
  About with firmware versions and a warning when the firmware changes.
- **Firmware update check:** on start the controller's firmware is compared with Razer's public manifests
  (`synapse-x-assets.razerzone.com/A3F/{fw,rf,dock}/manifest.json`); if newer, a notice with a button to the
  official updater page. The updater's download URL contains the file's MD5
  (`dl.razerzone.com/drivers/WolverineV3Pro/win/<MD5>/WolverineV3Pro_0A3F_FirmwareUpdater_vX.exe`), so a new
  version can't be downloaded automatically. The app never flashes firmware itself — use Razer's official updater:
  <https://mysupport.razer.com/app/answers/detail/a_id/14630> (general page: a_id 14587).

## Install (no build needed)

1. Download `WolverineToolSetup-<version>.exe` from Releases and run it.
2. Pick the install folder (default `D:\Programs\Wolverine Tool` if `D:\Programs` exists).
   Setup enables Windows Developer Mode (required for the app package) and registers the app;
   it appears in the Start menu and in *Installed apps* (uninstall from there).
3. After a Windows reinstall: in the app ⚙ → **Backup** → *Restore from backup*.

App data lives in `Documents\Wolverine Tool` by default (follows Documents folder redirection)
and is independent of the install folder:

```
profiles/library/        one JSON file per profile
profiles/slots.json      which library profile belongs to slot 1..4
profiles/snapshots/      controller state captured on connect and before every write
profiles/calibration/    factory + pre-change stick calibration per controller
profiles/settings.json   custom colors
logs/                    app logs: app_yyyy-MM-dd.log, one per day, older than the retention setting deleted
config.json              language, theme, paths, settings, known firmware
```

Close Razer's own apps (Controller Setup for Xbox, Synapse) while using Wolverine Tool.

## Repository layout

```
src/                 WPF app (.NET 10); MainWindow is split into partials (Connection, Slots, Library, Editor, Session)
  Interfaces/        service contracts, registered in App.xaml.cs (Microsoft.Extensions.DependencyInjection)
  Services/          Xbox-mode controller wrapper (WolverineDevice), stores, backup, data move, firmware check, log, settings
    Hid/             PC mode: HID transport, Razer packets, HidControllerSession (reads, writes, calibration, polling)
    Calibration/     stick / trigger calibration wizards (pure logic, fed with ADC samples)
    Ui/              theme, shell, restart, window factory
  Models/            profile, catalog, records and enums (one type per file)
  ViewModels/        slot rows and editor option lists
  Views/             Settings, Calibration and message dialog windows
  Helpers/           pure helpers (search, paths, JSON, Razer payload import, converters)
  Localization/      Strings.en.xaml, Strings.uk.xaml (English is the default)
  Assets/controller/ controller pictures (M1–M6 highlighted)
tests/
  WolverineTool.Tests/  NUnit tests: models, helpers, calibration wizards, stores, backup, data move, settings,
                        PC-mode session against a fake controller (bytes captured from the real one)
native/              Razer's WinRT DLLs (ControllerAPIs, HaileyGameController) — used as-is
package/             AppxManifest + assets for loose-file registration
installer/           Inno Setup script + registration script
tools/               build-layout, build-release, make-icons, razer-backup;
  RzProbe/           read-only PC-mode probe (sends only get commands from a list file)
docs/                razer-app-reference.md — everything known about Razer's Xbox app and its protocol
                     pc-mode-protocol.md — PC-mode (Synapse) protocol: every command used, with verified bytes
                     pc-mode-plan.md — how PC-mode support was built, step by step
reference/           local copy of Razer's app (git-ignored, never published)
```

## Develop

- Open `WolverineTool.slnx` in Visual Studio (x64).
- Code style: `.editorconfig`; check with `dotnet build WolverineTool.slnx --no-incremental -p:EnforceCodeStyleInBuild=true`
  (0 warnings expected). Tests: `dotnet test WolverineTool.slnx` (no controller needed).
- `deploy.ps1` — build + register `<repo>\layout` for testing (Developer Mode required).
  This replaces the installed registration; reinstall from the installer afterwards.
- `tools\build-release.ps1 -Version X.Y.Z [-Publish]` — Inno Setup installer in `dist\`
  (and a GitHub release with `-Publish`). Bump `<Version>` in `src\WolverineTool.csproj` and
  `Version` in `package\AppxManifest.xml` first.
  Needs the Inno Setup compiler: `winget install JRSoftware.InnoSetup --scope user`.
- `tools\make-icons.ps1` — regenerate icons.
- Failed experiments kept for reference: branches `experiment/inprocess-reconnect` (re-create
  Razer's library in-process) and `feature/device-host` (library in a helper process).

## Notes

- Razer's `ControllerAPIs.Hailey` needs a `CoreWindow`; XAML Islands provides one (`src/Native/CoreWindowShim.cs`).
  It can be created only once per process.
- Only M1–M6 can be remapped, in both modes; the firmware has no mapping for the main buttons.
- `SetStaticEx` needs `mode = 1` with a continuous index (0–7 preset, 8–15 custom); palette is BGR.
- `GetEffect()` returns the **active** slot's color for every slot → color is verified only for the active slot.
- Wireless sessions are flakier than cable — prefer cable when writing settings.
- UI icons are vector paths (`src/Helpers/MappingTargetIcons.cs`), not font glyphs — symbol glyphs
  rendered as empty squares on some systems.
- PC mode: the controller has no Hypershift layer, macros or Razer-key bindings for controllers (Synapse doesn't offer
  them either), so the app doesn't either.
- Tested with controller FW 2.4.0.0, radio 2.0.2.0, dongle 2.0.3.0.
