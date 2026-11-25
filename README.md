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

## Build & install

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy.ps1
```

Then start **Wolverine Tool** from the Start menu. Close Razer's app while using it.

## Notes

- Razer's `ControllerAPIs.Hailey` needs a `CoreWindow`; XAML Islands provides one (`src/Native/CoreWindowShim.cs`).
- Only M1–M6 can be remapped; firmware has no mapping for main buttons in Xbox mode.
- `SetStaticEx` needs `mode = 1` with a continuous index (0–7 preset, 8–15 custom); palette is BGR.
- `GetEffect()` returns the **active** slot's color for every slot → color is verified only for the active slot.
- Wireless sessions are much flakier than cable — prefer cable when writing settings.
