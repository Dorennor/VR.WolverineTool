# Razer "Controller Setup for Xbox" — reverse-engineering reference

Everything learned about Razer's official app (v1.7.162.0) while building Wolverine Tool.
Historical: since 2026-12-23 Wolverine Tool uses none of it and talks to the controller itself (`xbox-mode-protocol.md`).
Written so the original app can be uninstalled without losing knowledge.

A local copy of the app's code (JS/HTML/manifests/winmd/bundled firmware) is kept in
`reference/razer-app-1.7.162/` (git-ignored — Razer's code, not ours to publish; lives on D:).
`_projection_ControllerAPIs.cs` there is the full C# projection of the native API.

---

## 1. Package & files

| | |
|---|---|
| Store name | Razer Controller Setup for Xbox |
| Package | `37003RazerUSALtd.RazerWolverineforXbox_1.7.162.0_x64__fm2vaa0rg472m` |
| PFN | `37003RazerUSALtd.RazerWolverineforXbox_fm2vaa0rg472m` |
| Install dir | `C:\Program Files\WindowsApps\<package>` |
| Data | `%LOCALAPPDATA%\Packages\<PFN>\LocalState` |
| Main log | `LocalState\uilog.txt` (≈5 MB, trimmed by the app; contains **full profile payloads** for every read — basis of `tools/razer-backup.ps1`) |
| Native log | `LocalState\rzgamepadlog.txt` (HID path diagnostics, overwritten each launch) |
| Session | `LocalState\_sessionState.json` (last page, controller id) |
| Settings | `Settings\settings.dat` (registry hive: `localSettings` — rateUs counters, synapse prompt) |
| Downloaded firmware | `LocalState\<PID hex>-<component>-<file>` |

App type: **WinJS (HTML/JS) UWP**, runs in WWAHost. Entry `index.html`. Capabilities: `internetClient`,
`humaninterfacedevice` (usage 0001:0000, 0001:0005). Dependencies: `Microsoft.VCLibs.140.00`,
`Microsoft.NET.Native.Framework.1.3`, `Microsoft.NET.Native.Runtime.1.4`. Sentry telemetry is wired in.

## 2. Architecture

```
JS (WinJS UI, HaileyCore.js, profilemanager.js, devices/2623/*)
 ├─ ControllerAPIs.dll   C++/CX WinRT  — GIP (Xbox) path. Classes: Hailey, HaileyControllerObject, …
 │    └─ HaileyGameController.dll — CustomGameController.HaileyController, a
 │         Windows.Gaming.Input.Custom GIP factory (GipGameControllerProvider)
 └─ 37003RazerUSALtd.RazerWolverineforXbox.dll — .NET Native "Razer.Gamepad" (HID path, PC mode)
```

- `new ControllerAPIs.Hailey()` registers the GIP factory and raises `haileyAdding`, `haileyAdded(HaileyControllerObject)`,
  `haileyRemoved(string id)`, `deviceCallback(string json)`.
- **Hailey's constructor calls `CoreWindow.GetForCurrentThread()`** — crashes (null deref) in a non-UWP process.
  Up to 0.9.1 Wolverine Tool solved it with XAML Islands through raw WinRT activation: factory
  `Windows.UI.Xaml.Hosting.WindowsXamlManager`, `IWindowsXamlManagerStatics` `28258A12-7D82-505B-B210-712B04A58882`,
  vtable slot 6 = `InitializeForCurrentThread`; once per process, the returned manager must stay referenced.
- ControllerAPIs uses `Windows.Storage.ApplicationData` → needs package identity (we register a loose package).
- Native DLLs import `VCRUNTIME140_APP/MSVCP140_APP/CONCRT140_APP/VCAMP140_APP/vccorlib140_app` → need the UWP VCLibs framework.
- HID/PC mode: `Razer.Gamepad.Manager` (rzgamepadlog.txt) watches HID PIDs and maps them to GIP PIDs:
  `0x0A4C → 0x0A3F` (V3 Pro), `0x0A45 → 0x0A43`, `0x0A74/0x0A75 → 0x0A72`, `0x0A78/0x0A79 → 0x0A76`,
  `0x0A7C/0x0A7D → 0x0A7A`. In Xbox mode no HID device is found (GIP is used).
- App flow on connect: `checkFirmwareAndNavigate` → firmware/RF/dock version check (network manifests) →
  `profile.html` → `getProfileDataFromFirmware` for slots 1..4 → upload each to the cloud.

## 3. Devices

| Const | PID | Product |
|---|---|---|
| SAGE_T1X | 0x0A3F (2623) | **Wolverine V3 Pro** (wireless + HyperSpeed dongle). Lighting, power saving, battery |
| SAGE_T2X | 0x0A43 (2627) | Wolverine V3 (wired) |
| SILVER_T1X | 0x0A72 (2674) | Silver T1 controller (dongle 0x0A76 aliases to it) |
| SILVER_T2X | 0x0A7A (2682) | Silver T2 |

"Sage family" = all four. V3 Pro definition (`devicefactory.js` `SageT1`): `numOfMFKeys: 6` (M1–M6),
`supportDeadzone: true`, 4 slots with on-controller shortcuts **slot1 = O + A, slot2 = O + B, slot3 = O + X,
slot4 = O + Y** ("O" = the profile/function button). Defaults: lighting spectrum 100%, mappings NONE,
deadzone 7/7 + preventDouble, circularity standard, ignoreDiagonals false, vibrationHaptics 4,
triggers analog 0–100, actuation 10, rapid off.

Official V3 Pro menu (`html/profile_edit.html` + `js/profile_edit.js`): Assign buttons (M1–M6),
Thumbstick settings (deadzone, prevent double deadzone, circularity, clutch sensitivity), Trigger settings,
D-pad settings, Haptic strength, Lighting, **Wireless power saving** (sleep timer). Calibration is reached from
the deadzone page (stick "Calibrate") and from the calibration tester (triggers).

### Official UI value ranges (V3 Pro)
| Setting | Values |
|---|---|
| Deadzone L/R | steps 0, 3, 5, 7, 9, 11, 13, 15 % (default 7) |
| Clutch sensitivity | OFF(0), 1..10 |
| Trigger analog range | 0..100 (from/to) |
| Trigger actuation (digital) | 1..100 |
| Haptic strength | 0..6 |
| Brightness | 0, 25, 50, 75, 100 |
| Spectrum speed | Slow=1, Medium=0, Fast=2 |
| Sleep timer | 5, 15, 30, 45, 60 min |
| Custom colors | up to 8 |

## 4. Native API (ControllerAPIs)

`Hailey`: `getControllers()`, `getPublicKey()`, `getPrivateKey()` (cloud HMAC), `GetPlatForm()` (0 = Windows),
`getControllerIndexBySerialNum`, `Notify(json)`, events above. (Also leftover MS sample methods `GetPrimesOrdered` etc.)

`HaileyControllerObject` (JS uses camelCase of the same names):
- Info: `getId()` (e.g. `<scrambled id>` = serial, used as cloud id), `getName()/setName(name)` (≤24 chars on T1X),
  `getSerialNumber()`, `GetPid()/GetVid()`, `getEdition()`, `getConnectionType()` (1 seen on cable),
  `getFWVer(bool fromDevice)`, `getRFFWVer`, `getDockFWVer` (0xFFFFFFFF = no dongle → cable; 0 = read failed),
  `getConsolidatedFWVer`, `GetBatteryLevel()`, `GetChargingStatus()`, `GetBatteryLowLevel/CriticalLevel` (+setters),
  `getPollingRate/setPollingRate`, `getUSBDeviceEnumerate/set…`, `getSensaHDHapticState/set…`,
  `restartDevice()`, `resetDevice(bool factory)` — **never call the last two casually**.
- Profiles: `SetTempProfile(int slot)` / `ClearTempProfile()` — select the slot that following get/set calls target;
  `GetOBMActiveProfile()/SetOBMActiveProfile(int)` — active slot (1..4, −1 on failed read);
  `GetProfileName(uint)` / `SetOBMProfileName(uint, string)` (also `SetProfileName`);
  legacy `SetActiveProfile/GetActiveProfile/SwitchProfile` (non-Sage).
- Mapping: `GetMapping2(key) → HaileyMappingInfo{GetType(), GetMappingKey(), GetParam1(), GetParam2()}`,
  `SetMapping(key, target, p1, p2)`, `SetButtonMapping`, `SetFocusMapping`, `SetAgileMapping`, `GetKeyCode/GetKey`.
- Lighting: `GetEffect() → HaileyLightingInfo{GetEffectId, GetMode1, GetMode2, GetSpeed, GetNumberOfClrs, GetColors}`,
  `SetStatic(clr)`, `SetStaticEx(mode, index, IList<uint> customColors)`, `SetSpectrum()/SetSpectrum(speed)`,
  `SetBreathing/SetReactive/SetImmersive/SetWave` (older devices), `SetNone()`, `Set/GetBrightness`, `Set/GetGameMode`, `getDirectionString`.
- Sticks/triggers: `Get/SetCenterDeadZoneSizeByJoystick(dz, joystick 1|2, preventDouble)`, `SetCenterDeadZoneSize`,
  `Get/SetAnalogStickCircularity(0 std|1 circular)`, `Get/SetTriggerMode(trigger 1|2, 0 analog|1 digital)`,
  `Get/SetAnalogTriggerRange(trigger, start, stop)`, `Get/SetDigitalTrigger(trigger, actuationPt, rapid)`,
  `Get/SetDPadIgnoreDiagonals`, `Get/SetSOCDCleaning` (not on V3 Pro).
- Haptics: `Get/SetVibrationScale(motorId, percent)` (V3 Pro: motors 1,2,4,8), `Vibrate(motor, level, ms)`,
  `Set/GetHapticIntensityLevel`, `GetInterHapticsHapticsGain`.
- Power: `Get/SetTimeToSleep(seconds)`.
- Calibration: `GetADCInfo() → HaileyADCInfo.ADCData (sADCData)`, `Get/SetJoystickCalibrationData(1|2, HaileyJoystickCalibrationData.CalDataJS)`,
  `Get/SetTriggerCalibrationData(1|2, HaileyTriggerCalibrationData.CalDataTR)`, `StartCalibration/EndCalibration`.
- Firmware: `UpdateFirmware(fileName, shouldSkipVerify)`, `UpdateRfFirmware(fileName)`, `AbortFirmwareUpdate()`.
- Misc: `GetCurrentReading()` (Windows.Gaming.Input GamepadReading), `SetSynapseMode(bool)` (only for devices with a mapping button).

Structs (bytes, values are 16-bit split into H/L, `makeWord(H,L) = (H<<8)|L`):
- `sADCData`: LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger (each _H/_L). Range 0..4096, center ≈2048 (V3: 0..1024/512).
- `sCalDataJS`: xMid, xMin, xMax, yMid, yMin, yMax (each H/L).
- `sCalDataTR`: Min, Max (each H/L).

## 5. On-board profile protocol (as used by Razer, verified by us)

Read one slot (Razer `getOnboardPayload`): `SetTempProfile(slot)` → GetEffect, GetBrightness → circularity →
deadzone L, R → GetVibrationScale(1) → GetTimeToSleep → DPad diagonals → trigger mode/range/digital L,R →
GetMapping2(M1..M6) → GetGameMode → `ClearTempProfile()`. Name via `GetProfileName(slot)` (outside temp).

Write one slot (`savePayloadToOnboard`, T1X branch): `SetTempProfile(slot)` → lighting → `SetMapping` ×6 →
circularity → deadzones → per trigger SetTriggerMode/SetAnalogTriggerRange/SetDigitalTrigger →
SetDPadIgnoreDiagonals → `SetVibrationScale` motors 1,2,4,8 → SetTimeToSleep(min*60) → `ClearTempProfile()`;
then `SetOBMProfileName(slot, name)`.

Encodings:
- Vibration level 0..6 ↔ percent `[0,17,33,50,67,83,100]` (read: `round(raw*6/100)`).
- Clutch targets `SENSITIVITYCLUTCHLEFT/RIGHT/DUAL`: `SetMapping(key, target, clutchL, clutchR)` (0 = OFF; native scales ×10).
- `GetMapping2` type 3 = remap on M-keys; main buttons (A, LB, UP, …) return type 0 / empty — **firmware has no
  main-button remap in Xbox mode**; `VIEW`/`MENU` lookups even time out (~1.3 s).
- Mapping targets offered by the official UI: A B X Y LB RB LT RT L3 R3 UP DOWN LEFT RIGHT VIEW MENU,
  SENSITIVITYCLUTCHLEFT/RIGHT/DUAL, VOLUMEMINUS, VOLUMEPLUS, NONE. Unset reads back as `NONE`; `""` means a failed read.
- Lighting effect ids: `staticex`/`static`, `spectrum`, `none`. **SetStaticEx must be called with mode = 1 and a
  continuous index 0..15** (0–7 presets, 8–15 custom); passing mode 0 is ignored. Custom color list arg = all custom
  colors as BGR uints. Read: mode2 > 7 → custom (index − 8, mode 1).
- Colors are **BGR** (`0x00BBGGRR`). Preset palette (index 0..7): green, cyan, blue, purple, **red (4)**, orange, yellow, white.
  `hexColorToDec("#RRGGBB")` swaps to BGR.
- **`GetEffect()` returns the ACTIVE slot's effect/color regardless of `SetTempProfile`**; brightness *is* per slot.
- Spectrum speed: 1 slow, 0 medium, 2 fast. Brightness percent; device notifications report 0/63/127/191/255.

## 6. Device notifications (`deviceCallback`, JSON)

`{"notification": {"serialNumber": "<id>", "type": "...", "value": ..., ...}}` — raised when settings change on the
controller itself (shortcut combos) or by the firmware:
- `profileswitching` value = slot 1..4
- `hapticstrength` value 0/17/33/50/67/83/100
- `chromabrightness` 0/63/127/191/255 ↔ 0/25/50/75/100 %
- `chromaeffect` 0 none, 1 static, 3 spectrum (13 = static in another handler)
- `chromaanimationspeed` 0 med, 1 slow, 2 fast
- `chromacolor` `{color:{rgb, mode, index}}`
- `remapping` `{mappings:{M1:..}}`
- battery: `charging` / `notcharging` / `low`
- firmware: `{"command":"fwupdate_progress","value":"<percent>"}` and completion messages.

## 7. Razer app bugs we found (why profiles "died")

1. Sessions are sometimes **bad**: reads silently return garbage (empty names, brightness −1, empty mappings,
   trigger range 0–0, FW 0.0.0.0, controller name like `'ro'`/`''`). Happens on cable too, more on the dongle,
   often right after connecting; sometimes the session degrades mid-way.
2. `devices/2623/profile.js:getProfileDataFromFirmware` — empty name ⇒ `setOBMProfileName(slot, "Profile N")`
   **writes the default name into the controller**. Same pattern in `profile/MenuState.js:294` (loadProfiles).
3. Garbage payloads are uploaded to the cloud (`createOrUpdate`) → cloud copy corrupted too.
4. Active slot read −1 ⇒ app "falls back" to slot 1 and writes it.
5. Connecting sometimes stalls after `haileyAdding` (no `haileyAdded`).
Razer added `PROFILE_NAME_DIAG` logging in 1.7.x but never stopped writing.

## 7a. THE FOREGROUND RULE (most important finding)

**Razer's library only talks to the controller while its process owns the foreground window.**
Verified 2026-11-26 with a separate "device host" process (branch `feature/device-host`):
- without the foreground, `haileyAdding` arrives but `haileyAdded` never does (the "stall");
- with the foreground (host showed a 1x1 window and activated it) the controller was added in 0.6 s;
- the moment the foreground went back to another process, every read returned zeros
  (FW `0.0.0.0`, empty names, brightness −1) — exactly the "bad session" symptoms;
- keeping the foreground in the host → all reads healthy.
Consequences: a background helper process can never work; Hailey can't be re-created in-process
either (the custom GIP factory registers once per process; a second Hailey never receives the
controller — branch `experiment/inprocess-reconnect`). Reconnect = restart the app, and the app must
only talk to the controller while its window is active. This rule most likely also explains why
Razer's own app wrote garbage into profiles (it reads/writes when it is not in front).

## 7b. Presence in Windows (PnP), verified on cable 2026-11-26

- `USB\VID_1532&PID_0A3F\<serial>` (class XboxComposite, service `dc1-controller`) exists whenever the cable is
  plugged in — the cable powers the controller, so it is there even when the controller is off.
- Only when the controller fully wakes up does Windows add a child `USB\VID_045E&PID_02FF&IG_00\…` (Xbox game
  controller). Off, or lit but not fully on → no child. Wolverine Tool uses this for Absent / Off / On.
- Dongle: not verified yet (assumed the same: dongle node present, child only while the controller answers).

## 8. Calibration (implemented in Wolverine Tool 0.4: sticks only)

Sticks (`devices/2623/recalibration/recalibration.js`): poll `getADCInfo()` every ~4 ms. Steps 1–4: move the stick
to an edge and back to center (step 1 = right, then the other directions), confirm each with **LB**; each confirm stores
a center reading; center = average of the 4. Validates deadzone. Step 5: rotate the stick fully **3 times**
(8 sectors must be hit per rotation) while tracking min/max X/Y. Boundaries shrink inward by `TOLERANCE = 12 %`:
`bMin = floor(c − (c − min)·0.88)`, `bMax = floor(c + (max − c)·0.88)`. Reject if min ≥ max or center outside.
Write `sCalDataJS` (mid/min/max as H/L bytes) via `setJoystickCalibrationData(1 left | 2 right, data)`.
Constants: ADC 4096/2048 (V3 Pro), VALIDITY_THRESHOLD 0.25, rotation edge threshold 0.75.

Triggers (`js/trigger_calibration.js`): released trigger rests ≈ half scale; press fully and **hold 2 s** → `min`;
release and settle → `max` (direction of travel is measured, not assumed); write `sCalDataTR` via
`setTriggerCalibrationData(1|2, …)`; `getTriggerCalibrationData` reads the current one.

Safe plan: read current `CalDataJS/CalDataTR` for both sticks/triggers and save to JSON **before** anything; offer restore.

**Verified on the user's V3 Pro (Wolverine Tool 0.4.x):**
- Factory stick calibration (raw counts): LS X 825/2205/3441, Y 765/2027/3227; RS X 815/2011/3252, Y 896/2045/3385.
  Real travel is only ≈ ±1300 counts around ≈2000–2200 — thresholds must be relative to the stick's own
  calibration, not to the 4096/2048 ADC span (an "edge = 0.75 × 2048" threshold is unreachable).
- **`GetTriggerCalibrationData(1|2)` returns the matching STICK's first 4 bytes** (LT = LS xMid/xMin, RT = RS xMid/xMin)
  → trigger calibration is not readable on the V3 Pro. Razer's app only offers trigger calibration on the Silver
  family; for the V3 Pro it calibrates sticks only (from the deadzone page). Wolverine Tool does sticks only.
- Triggers rest at ≈1555 / 1625 raw.
- `GetCurrentReading()` (Razer's) reports stick **Y inverted** compared to Windows.Gaming.Input (up = negative).

## 9. Firmware updates

Components: **fw** (controller MCU, NXP), **rf** (radio), **dock** (HyperSpeed dongle). Current device: FW 2.4.0.0,
RF 2.0.2.0, dock 2.0.3.0 (v1.7.162 manifests: latest FW v2.4.0.0, RF v2.0.2.0, dock v2.0.3.0).
Manifests: `https://synapse-x-assets.razerzone.com/A3F/{fw|rf|dock}/manifest-<appVersion>.json`, fallback
`…/manifest.json`, mirrors `synapse-x-assets.s3[.dualstack].us-east-1.amazonaws.com`. Bundled minimum firmware in
the package: `devices/2623/firmware/{fw/v2.0.8.0.hex, rf/v2.0.2.0.hex, dock/v2.0.3.0.hex}` + `firmware-manifest.json`
(copied to `reference/`). Flash: `updateFirmware(file, shouldSkipVerify)` (dock uses `true`, controller `false`),
`updateRfFirmware(file)`; progress via `fwupdate_progress` callbacks; dongle reconnection timeout 3 min.
Official standalone updater (download on support page a_id 14630, linked from a_id 14587; both bot-protected): `https://dl.razerzone.com/drivers/WolverineV3Pro/win/<MD5 of the file>/WolverineV3Pro_0A3F_FirmwareUpdater_v2.04.00_r1.exe`,
signed by Razer USA Ltd. — the MD5 in the path makes future URLs unpredictable.
`isDongle`: `getDockFWVer(true)` retried up to 10× while 0; dongle present if ≠ 0xFFFFFFFF.

## 10. Cloud (xbox.razerapi.com)

- `GET  /controller/{id}` → all profiles; `PUT /controller/{id}/profile/{profileId}`; `DELETE …/profile/{profileId}`.
- `GET/PUT /device/{id}` → device settings `{activeProfileId, customClrs:[{colorId,color:"#RRGGBB",x,y,lightnessPos}]}`.
- Headers: `X-HMAC-KEY = Hailey.getPublicKey()`, `X-HMAC-HASH = HmacSHA256("<METHOD>/<path>", Hailey.getPrivateKey())` (hex).
- Profile: `{profile_id, controller_id, profile_name, payload}`; fixed slots have ids `slot1..slot4`, `payload.fixed = true`.
Wolverine Tool does not use the cloud (keys are available through our projection if ever needed for import).

## 11. Razer payload schema (what uilog/cloud contain; our importer reads it)

```json
{ "version":1, "fixed":true, "shortcut":"O + A",
  "lighting":{"current":"static","brightness":25,"speed":0,"static":{"colors":[...8 BGR],"mode":0,"index":0},"gm":true},
  "sensitivity":{"focus":{"left":4,"right":4},"agile":{"left":5,"right":5},"clutch":{"left":5,"right":5}},
  "keymapping":{"M1":"B","M2":"X","M3":"Y","M4":"B","M5":"LB","M6":"A"},
  "vibrationWithHypersense":{"current":"hapticVibration"},"vibration":{"rear":10,"back":10},"hypersense":{"rear":10},
  "powersaving":{"enterSleepAfterMinutes":15},
  "deadzone":{"left":7,"right":7,"preventDoubleDeadzone":true},
  "circularityMode":"standard","vibrationHaptics":0,
  "triggerSettings":{"left":{"mode":"analog","rangeFrom":0,"rangeTo":100,"actuationPoint":10,"rapidTrigger":false},"right":{...}},
  "ignoreDiagonals":true }
```
uilog lines of interest: `[Profile] Updating fixed profile {json}`, `[Profile] All Profiles: [json]`,
`[PROFILE_NAME_DIAG]…`, `getOnboardPayload…`, `[GIP] …`, `[SAGET1X_UPDATER] …`.

## 12. Where to look in `reference/razer-app-1.7.162/`

| Topic | File |
|---|---|
| Device registry / defaults | `js/devicefactory.js`, `js/common/constants.js` |
| Controller wrapper (read/write payload) | `js/HaileyCore.js` |
| Discovery, events | `js/gamepads.js` |
| Cloud | `js/profilemanager.js`, `js/helpers.js` (`getHashString`, onboard ops) |
| V3 Pro pages | `devices/2623/*.js|html` (profile, buttonassignment, lighting, trigger_settings, thumbstick_settings, deadzone, dpad_settings, vibration, sensitivity) |
| Profile list/menu | `devices/2623/profile/{Menu,MenuState,ProfileList,Dialog}.js` |
| Notifications | `js/mappingCtrl.js` (~line 405) |
| Stick calibration | `devices/2623/recalibration/recalibration.js` |
| Trigger calibration | `js/trigger_calibration.js`, `js/calibration.js` |
| Firmware | `devices/2623/updater.js`, `devices/2623/firmware-updater/firmware-updater.js`, `devices/2623/firmware/` |
| Power saving | `js/wirelesspowersaving.js`, `html/wireless_power_saving.html` |
| Native API | `_projection_ControllerAPIs.cs`, `ControllerAPIs.winmd`, `Razer.Gamepad.winmd` |
| Product pictures (downloaded by the app at runtime, not in the package) | `_downloaded_images/2623_0/` (`main_with_lines_M1..M6.png` → resized into `src/Assets/controller/`) |

## 13. How Wolverine Tool up to 0.9.1 used the library (removed 2026-12-23)

Worth knowing if anything here is ever compared with Razer's library again:
- all calls on one dedicated thread, strictly one after another; every read repeated until two valid reads agree
  (up to 5 tries, 1 s pause after an invalid one, 300 ms otherwise); every write read back (up to 3 tries, 200 ms pause);
- `ClearTempProfile()` once at the start, in case a crash left the controller in "temporary slot" mode;
- a session counts as bad if the firmware is 0.0.0.0, the name isn't printable ASCII of 3+ characters, or a slot name is
  empty or differs between two reads;
- a slot read is invalid if: empty name, `SetTempProfile` false, brightness -1, `GetEffect` null (active slot), trigger
  range 0-0, empty mapping, or deadzones and sleep timer all 0;
- a calibration write needs about 150 ms before it reads back;
- `Vibrate(15, level, ms)`: 15 = all four motors;
- `getPollingRate` has no documented unit: 100 and up was taken as Hz, 1..10 as a rate code.

## 14. The Synapse installer that comes back by itself (removed 2026-12-23)

In PC mode Windows Update installs two Razer packages for `VID_1532&PID_0A4C`:

- `RzS4Ext_0A4C.inf` (Extension, on `HID\VID_1532&PID_0A4C&MI_01&Col04`) adds the software component
  `SWC\VID_RAZER&Razer_LWIWizard_0A4C`.
- `RzS4LWI_0A4C.inf` (SoftwareComponent) runs `RzS4LWIStub.exe`, which unpacks and starts Razer's installer
  (`Program Files (x86)\Razer`, `C:\Windows\Installer\Razer`, about 260 MB).

To get rid of it: delete both packages (`pnputil /delete-driver oemNN.inf /uninstall`; find the numbers in
`pnputil /enum-drivers`), then deny the component, in this order, because the policy also blocks its removal:
`HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions`, `DenyDeviceIDs` = 1 (DWORD), and in the subkey
`DenyDeviceIDs` the string `1` = `SWC\VID_RAZER&Razer_LWIWizard_0A4C`. Never deny the `HID\...Col04` id: that is the
interface the app talks to. The controller itself uses Microsoft's drivers only.
