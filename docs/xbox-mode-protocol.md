# Xbox mode protocol (Wolverine V3 Pro, PID 0x0A3F)

Observed on the cable, firmware 2.04, 2026-12-23. Commands and data are the same as in `pc-mode-protocol.md`; only the
transport and the packet length differ. Raw exchange: `captures/xbox-mode-connect-name-active-vibrate.txt`.

## Transport

Windows' own GIP driver: open `\\.\XboxGIP` (read/write, shared, overlapped), send IOCTL `0x40001CD0` to have the
connected controllers announced, then ReadFile / WriteFile. The general message format was described by TheNathannator:
https://gist.github.com/TheNathannator/bcebc77e653f71e77634144940871596

No Razer DLL, package identity, XAML Islands, CoreWindow or administrator rights are needed.
`RandomAccess` / `FileStream` don't work on this device ("does not support seeking"): use overlapped ReadFile / WriteFile.

20-byte header, little-endian: device id (8), command (1), flags (1), sequence (1), 0, payload length (4), 0 (4).
Requests are written with flags and sequence 0; the driver fills them in.

| Command | Direction | What |
|---|---|---|
| 0x02 | in | arrival, 33 bytes: device id (8), vendor id (2), product id (2), versions... |
| 0x03 | in | status, 4 bytes, periodic (seen: `80 00 00 28`) |
| 0x04 | in | descriptor, 264 bytes: vendor and product id, command lists, class name `Windows.Xbox.Input.Gamepad`, interface GUIDs |
| 0x09 | out | rumble, 9 bytes (standard GIP) |
| 0x0F | out | Razer request, 60 bytes |
| 0x10 | in | Razer reply, 60 bytes, about 8 ms after the request |
| 0x20 | in | input report |
| 0xE0 | in | focus, 8 bytes: first byte 1 = our process is in front |

Rumble sent by Razer's library for "all motors, level 30, 200 ms": `00 0F 1E 1E 1E 1E 14 00 00` = 0, motor mask, four
levels, duration in 10 ms units, delay, repeat. The capture shows the header and the payload together (29 bytes).

IOCTLs Windows' own `Windows.Gaming.Input` sends on this device: `0x40001C10` (4 bytes), `0x40001CD4`, `0x40001CD0`.

**Foreground rule:** without the foreground window requests get no reply (4 of 4 lost while minimized, 29 of 29 answered
in front). It is the driver's rule, not Razer's library's.

## Packet (60 bytes)

Same first 8 bytes as in PC mode (status, transaction id, remaining (2), protocol type, size, class, id), then 50 data
bytes, checksum at 58 (XOR of bytes 2..57), 0 at 59. Sizes above 50 are accepted; the reply is cut to 50 data bytes.
Razer's library always uses transaction id `1F`.

## What Razer's library sends when it connects

| Command | Size | Reply |
|---|---|---|
| `00/93` dongle firmware | 4 | status 5 on the cable |
| `00/91` | 2 | status 5 on the cable |
| `00/82` serial | 22 | ASCII |
| `00/86` | 2 | `00 00` (meaning unknown) |
| `00/87` full firmware version | 8 | `02 04 00 00` + zeros = 2.4.0.0 |

Without the foreground it repeats `00/93`, `00/91`, `00/87`, `00/81` every ~0.35 s and never reports the controller.

## Differences from PC mode

- Commands take the profile number directly, as in PC mode.
- Verified set commands (2026-12-23): `00/0E`, `00/34`, `02/0C`, `05/04`, `05/08`, `07/03`, `0C/02 05 06 12 13 15 16 17`,
  `0F/02`, `0F/04`. (`00/34` and `05/04` were observed from Razer's library.) Not tried here: `0C/19`, `00/05`.
- **Profile name** `05/88`: the reply always starts at the beginning of the name, whatever the offset. So one packet:
  at most 22 characters. Written with `05/08`: `P, offset 0 (2), size 0x40 (2)`, 44 bytes of text (verified). Whether
  `05/08` respects the offset is unknown; never write a second part.
- **Controller name** (Xbox mode only), size `2D` = 45, two parts of 40 bytes at offsets 0 and `0x28`:
  - get `00/B4`: `0, offset (2 BE), 0, 0` -> `0, offset (2), size (2) = 0x50, 40 bytes UTF-16LE`. The offset works here.
  - set `00/34`: `0, offset (2 BE), size (2) = 0x50, 40 bytes UTF-16LE`, zero-padded; both parts are always written.
- **Active slot**: get `05/84`, set `05/04`, size 1, `[slot 1..4]`.
- `00/93` dongle firmware: status 5 (not supported) on the cable; through the dongle no answer at all
  (1.5 s of silence while everything else answers, 2026-12-23). The app tells the two apart by this; the version can't be read.
- Lighting `0F/82`, `0F/84`: region 5 is used by Razer's app, region 0 answers the same.

## The dongle, and losing the foreground (2026-12-23)

- Reads, writes, renaming and switching slots work through the dongle. A reply takes about 20 ms (cable: 8 ms or less).
- Windows lists the dongle as `USB\VID_1532&PID_0A3F\0000000000000001`, the cable with the controller's own id there.
- A request sent while another window is in front gets no reply. The app checks the foreground
  process, waits, and sends the same command again; commands carry absolute values, so repeating a set is harmless.

## Dead end: Windows.Gaming.Input.Custom

A C# `ICustomGameControllerFactory` registers through `GameControllerFactoryManager` without package identity, but only
`CreateGameController` was ever called, never `OnGameControllerAdded`. Dropped in favour of `\\.\XboxGIP`.

## Still unknown

- Messages the controller sends by itself when settings are changed with its shortcuts (Razer's library turned them into
  the notifications listed in `razer-app-reference.md`, section 6).
- A way to read the dongle firmware in Xbox mode.
