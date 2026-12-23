# PC mode protocol (Wolverine V3 Pro, PID 0x0A4C)

Everything here was found in Synapse 4's device module (product 2636, `rzDevice25SagePC` + `rzDevice25Controller` +
`obmEngineController`) and **verified by read-only probes** on firmware 2.04 (2026-12-12), unless marked otherwise.

## Device in PC mode

`USB\VID_1532&PID_0A4C` composite:

| Interface | What | Notes |
|---|---|---|
| MI_00 | Xbox 360 controller (XInput) | what games see |
| MI_01 COL01 | HID keyboard | on-board keyboard bindings come out here |
| MI_01 COL02 | HID consumer control | media keys |
| MI_01 COL03 | HID mouse | not offered by Synapse for this model |
| MI_01 COL04 | vendor collection, feature report 91 bytes | **configuration channel** |
| MI_02 | audio (Sensa HD haptics) | |

No Razer DLLs, package identity or foreground window needed: plain `HidD_SetFeature` / `HidD_GetFeature`
on COL04 (open with read/write, share read/write).

## Packet

Feature report ID **4**, 91 bytes = report ID + 90-byte Razer packet:

| Byte (after report ID) | Field |
|---|---|
| 0 | status (request 0; reply 1 busy, 2 ok, 3 fail, 4 timeout, 5 not supported) |
| 1 | transaction id (Synapse: 1..31 cycling) |
| 2–3 | remaining packets (0) |
| 4 | protocol type (0) |
| 5 | data size |
| 6 | command class |
| 7 | command id (bit 7 set = get) |
| 8–87 | arguments / data (80 bytes) |
| 88 | checksum = XOR of bytes 2..87 |
| 89 | reserved |

Send with SetFeature, then poll GetFeature (~15 ms) until transaction id, class and id match and status ≠ busy.
Set commands use the get id with bit 7 cleared (e.g. get `0x8C` / set `0x0C`).

## Commands (P = profile 1..4)

### Device (class 0x00)
| Get | Size | Args | Reply (verified) |
|---|---|---|---|
| 0x81 firmware | 2 | | `02 04` = 2.04 |
| 0x82 serial | 22 | | ASCII |
| 0x84 device mode | 2 | | `00 00` normal |
| 0x85 polling period | 1 | | `01` = 1000 Hz (Synapse enum: 1 = 1000, 2 = 500, 3 = 333, 4 = 250, 5 = 200, 8 = 125, 10 = 100; Synapse UI offers 250 / 1000, wired only) — set 0x05 |
| 0x8E profile polling period | 2 | `P` | `P, 01` = 1000 Hz for that profile — set 0x0E. Which of the two Synapse uses depends on its device config (`isObm.pollingRate`); to be confirmed by changing it in Synapse |
| 0xD6 PC-mode LED behaviour | 1 | `00` | `00` — set 0x56 |
| 0xC0 USB high-speed polling | | | not supported |

### Power (class 0x07)
| Get | Size | Reply |
|---|---|---|
| 0x80 battery | 2 | `00 FF` → byte 1 = level 0..255 |
| 0x84 charging | 2 | `[battery id, status]`, `00 01` = charging. Synapse's enum: 0 not charging / full, 1 charging, 2 failed, 3 foreign object, 4 fast charging, 5 full charging |
| 0x83 time to sleep | 2 | `84 03` = 0x0384 = 900 s (little-endian, as Synapse's Sage module reads it) — set 0x03 |

### Profiles (class 0x05)
| Get | Size | Args | Reply |
|---|---|---|---|
| 0x80 number of profiles | 1 | | `04` |
| 0x81 profile id list | 80 | | `04 01 02 03 04` |
| 0x84 active profile | 1 | | `01` — set 0x04 |
| 0x88 profile name | 80 | `P, offH, offL, sizeH, sizeL` | `P, off(2), size(2), UTF-16LE name` — set 0x08 (Synapse writes in 64-byte chunks) |

Names on the controller are the same as in Xbox mode ("Bloodborne", "Dark Souls"): **the on-board profiles are shared
between the two modes.**

### Button bindings (class 0x02)
| Get | Size | Args | Reply |
|---|---|---|---|
| 0x84 button id list | 80 | | `06 10 11 12 13 14 15` → only **M1–M6 (16–21)** are remappable |
| 0x8C button assignment | 80 | `P, button, layer (0 normal, 1 Hypershift)` | `P, button, layer, function, size, data…` — set 0x0C (same layout) |

Every other button id (A/B/X/Y 32–35, bumpers 36–37, triggers 38–39, stick clicks 40–41, D-pad 44–47, View/Menu 52–53,
clutch 55/56/58, stick directions 128+) returns **fail**: the firmware cannot remap them.

| Function | Size | Data | Verified example |
|---|---|---|---|
| 0x00 off | 0 | | M6 Disable |
| 0x02 keyboard | 2 | HID modifier bitmask (Ctrl 01, Shift 02, Alt 04, Win 08, right-hand 10/20/40/80), HID usage | `00 09` = F; `06 1E` = Shift+Alt+1 |
| 0x0A media | 2 | consumer usage, little-endian | `E9 00` = Volume Up |
| 0x10 controller | 1 | button code (same ids as above: 0x20 A … 0x2D D-pad down) | `21` = B |
| 0x10 controller, own id | 1 | the button's own id (`10` for M1) = Synapse "Default", shown as Disable | M1 Default |

Synapse's UI for this model offers only Default / Keyboard / Controller / Multimedia / Disable. Its shared code also
knows mouse (0x01), macros (0x03–0x05, 0x0F), Hypershift and turbo: **untested on this controller**. The Hypershift
layer reads back (empty).

**Assumption, not verified:** the app reads media `E9 00` / `EA 00` as its Xbox-mode targets `VOLUMEPLUS` /
`VOLUMEMINUS`. Whether Xbox mode stores volume the same way (and whether a PC-mode write of `E9 00` behaves like the
Xbox-mode target) is checked in step 3; until then a mismatch here shows up as a slot difference, never a write.

### Controller (class 0x0C) — control ids: sticks L 1, R 2; triggers L 1, R 2; vibration motors 5–8
| Get | Size | Args | Reply (profile 1) | Set |
|---|---|---|---|---|
| 0x80 control id list | 80 | | `06 05 06 07 08 01 02` | |
| 0x85 deadzone | 9 | `P, stick` | `P, id, dz(2 BE)=7, softBumper(2), deltaThreshold(2), preventDouble=1` | 0x05 |
| 0x82 clutch sensitivity | 3 | `P, stick` | `32` = 50 | 0x02 |
| 0x92 circularity | 3 | `P, stick` | `00` standard | 0x12 |
| 0x95 trigger mode | 3 | `P, trigger` | `00` analog (1 digital) | 0x15 |
| 0x93 trigger range | 4 | `P, trigger` | `00 64` = 0..100 | 0x13 |
| 0x96 digital trigger | 4 | `P, trigger` | `0A 00` = actuation 10, rapid off | 0x16 |
| 0x86 vibration scaling | 3 | `P, motor 5..8` | `43` = 67 % (haptic level 4 of 6) | 0x06 |
| 0x97 ignore D-pad diagonals | 2 | `P` | `01` (Synapse "4-way") | 0x17 |
| 0x98 raw analog data | 80 | | Lx, Ly, Rx, Ry, Lt, Rt, 16-bit big-endian | |
| 0x99 calibration | 51 | `stick/trigger id` + zeros | mid/min/max per axis, 16-bit BE | 0x19 |
| 0x9B SOCD cleaning | | | not supported | |
| 0x9C controller mode switch | | | not supported | |
| 0x07 vibration play once | 4 | `0, motor, ms(2)` | (set only, untested) | |

Synapse sets all four motors (5–8) to the same haptic value. Writes use the same byte layout as the replies
(Synapse's `setAnalog*` functions; deadzone values big-endian): e.g. set deadzone `0C/05` = `P, stick, dz(2 BE), soft(2),
delta(2), preventDouble`; set button `02/0C` (size 80) = `P, button, layer, function, size, data…` padded with zeros.
Synapse sends no "save" command afterwards: the controller stores each write itself.

**Clutch scale (verified 2026-12-13):** PC value = Xbox-mode value × 10 (all slots: Xbox 5 ↔ PC `32` = 50; Synapse's
maximum wrote `64` = 100 ↔ Xbox 10). Synapse only lets you change it after M1–M6 has a clutch binding.

### Lighting (class 0x0F) — region 0
| Get | Size | Args | Reply |
|---|---|---|---|
| 0x84 brightness | 3 | `P, 0` | `3F` = 63/255 ≈ 25 % — set 0x04 |
| 0x82 effect | 80 | `P, 0` (Synapse adds `0D 00 colorIndex` for static) | `P, 0, effect 0x0D (static extended), flags, rate, n=8, 8 × RGB` (the custom colors) — set 0x02 |

Effects verified with Synapse (2026-12-13), reply sizes vary: **static** `P, 0, 0D, colorIndex, mode, 08, 8 × RGB`
(the 8 preset colors: green 00FF00, teal 00FFFF, blue 0000FF, purple 800080, red FF0000, orange FFA500, yellow FFFF00,
white FFFFFF); **spectrum cycling** `P, 0, 03, 00, speed, 00` (Medium `00`, Fast `02`; Slow presumably `01`, unverified);
**none** `P, 0, 00, 00, 00, 00`. Synapse's UI offers only Static (8 presets + custom), Spectrum Cycling (Slow / Medium /
Fast) and None; brightness 0–100 %. Wired polling in Synapse's UI: only 250 / 1000 Hz.
Synapse is unreliable at applying changes: a static red / 100 % on profile 3 never reached the controller in two tries
(other changes in the same sessions did). Static color index and brightness writes are verified with our own writes.


## Profile names (05/08, get 05/88)

Arguments: profile, offset (2 bytes, big-endian), total size (2 bytes, big-endian), then the bytes. The wired PC-mode
reads return the UTF-16LE name Xbox mode writes, and Synapse's UTF-16 name writer for this device class
(setProfileNameStructure, chunks of 64 bytes at the given offset) uses the same layout. Wolverine Tool writes one
zero-padded 64-byte block at offset 0 (names are at most 24 ASCII characters), only when the name differs.

## Calibration (class 0x0C) — verified 2026-12-13

- `0C/98` raw analog (size 80): Lx, Ly, Rx, Ry, Lt, Rt as 16-bit big-endian counts, the same units as Xbox mode's ADC.
- `0C/99` calibration (size 51), args `[id]`, ids 1 left stick, 2 right stick, 4 LT, 8 RT. Reply: id, then 16 values
  (16-bit BE): LxMid LxMin LxMax LyMid LyMin LyMax, RxMid … RyMax, LtMin LtMax, RtMin RtMax; only the asked id's fields
  are filled. Stick values equal Xbox mode's GetJoystickCalibrationData byte for byte (same storage). Triggers read real
  values here (164 / ~1500) while Xbox mode returns stick data for them; trigger calibration stays not offered.
- `0C/19` set (size 51): same layout, id + only that id's fields, the rest zero (Synapse's
  setAnalogInputCalibrationDataAll). The app writes it only from the calibration window and verifies by reading back.
- PC mode's input tester uses XInput (first connected pad), Y flipped to Razer's Xbox-mode convention.
- The calibration backups are keyed by the controller id: the serial in PC mode, the scrambled id in Xbox mode
  (separate folders until step 8 links them).

## Polling rate (class 0x00) — from Synapse's code, 2026-12-13

- Codes (Synapse RATE_*): 1 = 1000, 2 = 500, 3 = 333, 4 = 250, 5 = 200, 8 = 125, 10 = 100 Hz. Synapse's UI offers 250 / 1000.
- Global: get `00/85` -> `[code]`, set `00/05` `[code]`.
- Per profile: get `00/8E` `[P]` -> `[P, code]`, set `00/0E` `[P, code]`. Synapse's config for this controller sets
  `isObm.pollingRate = true`, so Synapse uses the per-profile command (the global one only for devices without it).
- All read 1000 Hz on 2026-12-13: Synapse's 250 Hz never reached the controller.
- Wolverine Tool: per profile in the editor (written with the slot; PollingRates.Keep = not written / not compared, used for older files and Xbox-mode reads),
  global in the controller row (PC mode). 250 Hz = standard, 1000 Hz = faster cable-only mode (user, 2026-12-13); profiles default to "keep the controller's value", Reset = 250. Which one wins when they differ is not measured yet.

## Binding functions beyond Synapse's UI (step 7, from Synapse's code, 2026-12-13)

Synapse's function ids (rA): 0 Off, 1 ButtonCode (mouse), 2 KeyCode, 3/4/5/15 macros I-IV, 6 DPI, 7 Profile, 8 Lighting,
9 PowerKeys, 10 MediaKeys, 11 DoubleClick, 12 ModeButtonkey, 13 TurboModeKey, 14 TurboModeButton, 16 Controller,
17 RazerKey, 18 ScrollWheelMode, 21 Win8ShortcutsKey, 22 Perfect180.

Synapse's controller engine (obmEngineController) encodes only Disable, Mouse, Keyboard, RazerKey, Multimedia and
Controller, always on the normal layer. So:
- **Mouse** (function 1, data `[code]`: 1 left, 2 right, 3 middle, 4 back, 5 forward, 9 scroll up, 10 scroll down):
  added as an experimental PC-mode binding; the controller has its own HID mouse collection (MI_01 COL03).
  Whether the firmware accepts and sends it: **untested**.
- **RazerKey** (17): laptop functions (Fn, display brightness, keyboard backlight): not useful, not added.
- **Hypershift** and **macros**: never used by Synapse for controllers (no layer-1 writes, no macro storage); not added.
- Turbo (13/14) exists for keyboard/mouse bindings; not added (not asked for).

## Cable vs dongle in PC mode (verified 2026-12-13)

- Both have the same USB id (VID 1532 / PID 0A4C) in PC mode.
- `00/93` dock extended firmware (size 4) answers only through the dongle: `02 00 03 00` = dongle 2.0.3.0 (Synapse's
  isDongle test). On the cable it does not answer (confirmed 2026-12-13).
- On the dongle the controller reports 250 Hz for the global and every per-profile rate (cable: 1000 before), so
  1000 Hz is cable-only (user confirmed). The app then offers only 250 Hz globally, doesn't compare per-profile rates
  and doesn't write them.
- Per profile: Global (default, older files) / 250 / 1000. Global writes the slot's own rate = the global rate (cable),
  and changing the global rate updates the slots whose profile is Global (or have none).
- With the cable and the dongle both plugged in, Windows lists two COL04 interfaces (one per USB device); only one
  reaches the controller. The app follows a newly appeared interface, reconnects when the open one disappears, and an
  unhealthy session's automatic reconnect tries the other interface.

## Kept from the old README (facts about this controller)

- The Hypershift layer reads back empty; macros and Razer-key bindings are not offered by Synapse for controllers.
- `SetStaticEx` of Razer's Xbox library needs `mode = 1` with a continuous index (0-7 preset, 8-15 custom), colors are BGR.
- Presence: the cable powers the controller, so its USB device exists even while it is off. Xbox mode: the game controller
  child `USB\VID_045E&PID_02FF&IG_00` exists only while it answers. PC mode: the configuration interface does.
- Battery: estimated from the voltage; on the cable 99-100 %, the same battery on the dongle 84-90 %.
- Razer's firmware manifests: `synapse-x-assets.razerzone.com/A3F/{fw,rf,dock}/manifest.json`. The updater's download address
  contains the file's MD5, so it can't be predicted.
- The radio firmware version can't be read on the cable (Razer's library reports 0 as well).
