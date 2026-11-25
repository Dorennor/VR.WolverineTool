# Wolverine Tool

A stable desktop replacement for Razer's "Razer Controller Setup for Xbox" app,
for the **Razer Wolverine V3 Pro** (Xbox mode, PID `0x0A3F`, cable or HyperSpeed dongle).

## Why

Razer's app regularly wipes or renames on-board profiles. Root cause found in its logs and code:
connection sessions are sometimes "bad", reads silently return garbage (empty names,
brightness `-1`, empty mappings), and the app writes defaults back
(`setOBMProfileName(slot, "Profile N")`).

This tool:

- checks connection health before allowing any write, and blocks writes if the session degrades;
- reads every slot until two consecutive **valid** reads agree;
- verifies every write by reading it back (up to 3 attempts);
- keeps profiles as **JSON files** — the files are the source of truth, the controller is a copy.

## Layout

```
src/                 WPF app (.NET 10)
native/              Razer's WinRT DLLs (ControllerAPIs, HaileyGameController) — used as-is
package/             AppxManifest for loose-file registration
profiles/library/    one JSON file per profile
profiles/slots.json  which library profile belongs to slot 1..4
profiles/snapshots/  controller state captured on connect and before every write
deploy.ps1           build + register the app (requires Windows Developer Mode)
```

## Install (no build needed)

1. Download `WolverineToolSetup-<version>.exe` from Releases and run it.
2. Pick the install folder (default `D:\Programs\Wolverine Tool` if `D:\Programs` exists).
   Setup enables Windows Developer Mode (required for the app package) and registers the app;
   it appears in the Start menu and in *Installed apps* (uninstall from there).
3. In the app: ⚙ → **Data folder** / **Backup** → *Restore from backup*.

App data (profiles, slot assignments, snapshots, custom colors, logs) lives in
`Documents\Wolverine Tool` by default (follows Documents folder redirection) and is
independent of the install folder. `config.json` (language, theme, paths) is always there too.

Close Razer's own app while using Wolverine Tool.

## Develop

- Open `WolverineTool.slnx` in Visual Studio (x64).
- `deploy.ps1` — build + register `<repo>\layout` for testing (Developer Mode required).
- `tools\build-release.ps1 -Version X.Y.Z [-Publish]` — Inno Setup installer in `dist\` (and a GitHub release with `-Publish`).
  Needs the Inno Setup compiler: `winget install JRSoftware.InnoSetup --scope user`.
- `docs\razer-app-reference.md` — everything known about Razer's original app, native API, protocol quirks,
  calibration and firmware update flows. A local copy of the original app lives in `reference\` (git-ignored).
- `tools\make-icons.ps1` — regenerate icons.
- UI strings: `src\Localization\Strings.en.xaml` / `Strings.uk.xaml` (English is the default).

## Notes

- Razer's `ControllerAPIs.Hailey` needs a `CoreWindow`; XAML Islands provides one (`src/Native/CoreWindowShim.cs`).
- Only M1–M6 can be remapped; firmware has no mapping for main buttons in Xbox mode.
- `SetStaticEx` needs `mode = 1` with a continuous index (0–7 preset, 8–15 custom); palette is BGR.
- `GetEffect()` returns the **active** slot's color for every slot → color is verified only for the active slot.
- Wireless sessions are much flakier than cable — prefer cable when writing settings.
