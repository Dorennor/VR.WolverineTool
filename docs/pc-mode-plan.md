# Plan: PC mode support (draft for review)

Status: **draft, nothing implemented.** Protocol details: [pc-mode-protocol.md](pc-mode-protocol.md).

## Goal

One Wolverine Tool that works with the controller in **both** modes:

- **Xbox mode** (PID `0x0A3F`): as today, through Razer's WinRT library.
- **PC mode** (PID `0x0A4C`): new, straight over HID (Razer 90-byte feature reports), no Razer code.

The four on-board profiles are **the same storage in both modes** (verified: slot names match), so the profile library,
slots, snapshots and backups stay shared. The tool detects the mode by itself and shows what that mode can do.

**The tool's library is the only source of profiles.** Razer's PC-mode software has no profile library of its own
(Synapse manages only the 4 on-board slots), and all of the user's profiles already live in Wolverine Tool. So there is
nothing to import from Synapse or from PC mode: the PC-mode connection reads slots only for the safety checks (health
check, snapshot before a write, read-back after a write) and to show what is on the controller.

## What the user gets

| Feature | Xbox mode | PC mode |
|---|---|---|
| Everything the tool does today (M1–M6 to Xbox buttons, sticks, triggers, vibration, lighting, sleep, calibration, profiles) | ✅ (as now) | ✅ |
| M1–M6 → **keyboard key** with any Ctrl / Shift / Alt / Win combination (any key: F13–F24, numpad, …) | ❌ (the Xbox connection has no keyboard) | ✅ on-board, no background app |
| M1–M6 → **media key** (volume, play/pause, next, mute, …) | ❌ | ✅ on-board |
| **Polling rate** 250 / 1000 Hz (wired) | check what Razer's library offers (`get/setPollingRate`) | ✅ |
| Works with the window in the background, reconnect without restarting the app | ❌ (Razer library limits) | expected ✅ (to be confirmed) |
| Stick values that don't "drift" in the test window | fix | fix |
| Remap bumpers / triggers / A B X Y | ❌ firmware | ❌ firmware (only M1–M6 are remappable) |

Later experiments (PC mode, firmware may accept them though Synapse doesn't offer them): M1–M6 → mouse buttons,
Hypershift (second layer while a shift button is held), macros.

## Design

### Connection layer
- New interface `IControllerSession`: everything the UI needs — identity (serial, firmware), active slot, read slot,
  write slot, read/write a single setting, calibration, live readings, mode-specific capabilities.
- `GipControllerSession` = today's `WolverineDevice` behind the interface (no behaviour change).
- `HidControllerSession` = new: opens `MI_01&COL04`, packet builder (transaction id, checksum), send/poll with timeout and
  busy retry, one command at a time (lock), typed commands from the protocol doc.
- `IDevicePresenceService` learns both PIDs; on connect it creates the right session. Xbox-mode specifics (XAML Islands,
  foreground rule, restart-to-reconnect) apply only to the GIP session; the HID session reconnects in-process.
- `ControllerCapabilities` (per mode): which mapping kinds, polling rate, lighting effects, etc. The UI hides or disables
  what the current mode can't do, with a short note ("PC mode only").

### Profile model (library JSON)
- `MappingEntry` gets a **kind**: `Controller` (today's `Target`), `Keyboard` (modifiers + key), `Media` (key), `Disabled`.
  Old files load unchanged (no kind = Controller). `Profile.Version` 1 → 2.
- Value conversions verified on the device go into one place with tests (e.g. vibration level 4 ↔ 67 %, brightness
  25 % ↔ 63; clutch 5 ↔ 50 still **to verify**).
- A profile with keyboard/media bindings can still be written in Xbox mode: those buttons are left as they are on the
  controller and the user is told why. **Test needed:** what Xbox mode does with a keyboard binding (ignore it? report it
  as something odd?) — and make sure the Xbox path never "repairs" it away.

### Editor
- M1–M6 picker gets groups: **Controller** (as now), **Keyboard**, **Media**, **Disable**.
- Keyboard: "press a key" capture box + Ctrl / Shift / Alt / Win toggles; shows e.g. `Ctrl + Shift + F`; full key list
  as a fallback for keys that are hard to press (F13–F24).
- Media: list with icons (Volume up/down, Mute, Play/Pause, Next, Previous, Stop).
- Polling rate: 250 / 1000 Hz, only in PC mode on cable (and in Xbox mode if the library supports it).

### Safety (same rules as Xbox mode)
- Health check before writing (probe: firmware, profile list, active profile read back sane).
- Snapshot before every write, write journal, **read back and compare** after every write.
- Only commands seen in Synapse's code, with the argument layout Synapse uses. Unverified commands (mouse, Hypershift,
  macros) stay behind an "Experiments" switch, off by default.
- Never send firmware update, reset or "device mode" commands.

### Stick jitter (both modes)
- Find out what Synapse shows (its tester reads raw ADC `0C/98` and applies calibration + deadzone + rounding).
- Show the **processed** position (calibrated, deadzone applied, rounded to whole %), steady at 0 when the stick rests;
  raw numbers only in a separate "raw" line for diagnosis. Light smoothing only if still needed.
- Xbox mode: `GetCurrentReading` values get the same treatment.

## Steps (each ends with something you can test)

1. **Groundwork** — `tools/RzProbe` moved into the repo (read-only checker); `HidControllerSession` with reads only;
   PC mode shown as "connected (PC mode, read-only)" with firmware, battery, profiles and slot names.
   *Status (2026-12-13): done and live-tested (cable): connects in the background, reads all four slots, the library
   comparison works. Found and fixed: presence detection had been broken since 0.8.0 (cfgmgr32 entry points without
   the W suffix), in Xbox mode too.*
2. **Read everything** — read the four slots in PC mode (all settings + M1–M6 incl. keyboard/media) for the safety
   checks and the slot view; compare with the library profiles that were written in Xbox mode to confirm the shared
   storage field by field. No import feature.
3. **First writes** — M1–M6 bindings only, one slot, with snapshot + read-back. First real test: restore your
   Bloodborne M1–M6.
   *Status (2026-12-13): merged with step 4 — the app's write flow treats a verified write as "the whole profile is on
   the controller", and every setting's layout is now verified, so PC mode writes everything except profile names
   (Synapse's name format differs from Xbox mode's; names stay Xbox-mode only for now) and polling. Only whitelisted
   profile-setting commands can be sent. Live test PASSED 2026-12-13: all four slots restored from the library, each
   verified on the first attempt (~1.2 s per slot), no command refused; afterwards the controller matched the
   pre-Synapse dump byte for byte except vibration on slots 1–2 (now 0 = library) and brightness rounding (fixed to
   Razer's round-down).*
4. **All settings** — sticks, triggers, vibration, D-pad, lighting, sleep, profile name, active slot; polling rate
   (after the Synapse test below).
5. **Editor UI** — keyboard / media picker, capability-based hiding, "PC mode only" notes, translations (EN / UK).
   *Status (2026-12-13): done — "Keyboard key · PC mode" (click, press the key / combination) and five media keys in
   the M1–M6 lists; Xbox-mode writes of such profiles are refused up front. Keyboard and media keys confirmed working
   in use (user, 2026-12-13). Profile names are written in PC mode too (05/08, UTF-16).*
6. **Stick jitter fix** in both modes.
   *Status (2026-12-13): the "jitter" was the raw 12-bit sensor value shown as-is (Hall sensors wobble a few counts at
   rest; the firmware filters it). The calibration view now shows the stick / trigger position as games see it (whole
   %, steady at rest) plus the raw sensor with a 10-count display dead band (SensorStabilizer; calibration still uses
   raw values). Xbox mode only so far: the calibration view doesn't run in PC mode yet — a PC-mode "Calibration & test"
   (raw analog 0C/98, calibration 0C/99 / 0C/19, input via XInput) is a separate follow-up, and gets the same display.
   Follow-up done 2026-12-13: PC-mode calibration & test window. Steady values confirmed by the user in Xbox mode.*
7. **Experiments (optional)** — mouse, Hypershift, macros on M1–M6, behind the switch.
   *Status (2026-12-13): mouse buttons added (function 1; left, right, middle, back, forward, wheel) and confirmed
   working (user). Hypershift, macros and the Razer key: Synapse offers none of them for controllers; skipped.*
8. **Serial number in the UI** (user request) — show it next to the firmware versions, selectable and with a copy
   button; both modes (PC: 00/82, Xbox: ControllerAPIs getSerialNumber). Check that it matches the sticker.
   *Status (2026-12-13): done; both modes show the same serial (user).*
9. Docs (README), tests, release.
   *Status (2026-12-13): README updated for PC mode; 194 tests.*
10. **Battery % (user report, after everything else)** — 50–60 % after a full night's charge, jumps 50 → 65+ within
    minutes of charging. Log raw battery and charging status over time in both modes first; then smooth, or show
    "charging" instead of a misleading number.
    *Status (2026-12-13): the logs show the controller's own estimate is voltage-based (cable 99–100 %, dongle 84–90 %
    within minutes, ±5 % drift); Synapse shows the same raw value (floor(byte / 255 × 100)). The app now shows it
    rounded to 5 % with the charging state (PC 07/84, Xbox GetChargingStatus); the exact value is in the tooltip.*

## Open questions / tests for you

Closed 2026-12-13 (user test round):

- **Polling rate:** global (00/05) and per profile (00/0E) both implemented; per profile defaults to *Global*. Which of
  the two the firmware applies wasn't measured (Synapse is uninstalled, and the difference isn't noticeable on a
  controller); *Global* profiles keep both in step, so it doesn't matter for them.
- **Lighting:** static / spectrum / none look right in both modes (user).
- **Clutch value scale:** left as is; the user doesn't use clutch.
- **Vibration:** reads correctly in both modes now (user).
- **Wireless (HyperSpeed dongle) in PC mode:** same PID 0A4C; detected by the dock firmware query (00/93) answering.
  1000 Hz works on the cable only. Plugging the cable in / out is followed (user-confirmed).

Battery %: see step 10.
