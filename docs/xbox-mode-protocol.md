# Xbox mode protocol (Wolverine V3 Pro, PID 0x0A3F)

Observed on the cable, firmware 2.04, 2026-12-23. Commands and data are the same as in `pc-mode-protocol.md`; only the
transport and the packet length differ.

## Transport

Windows' own GIP driver: open `\\.\XboxGIP` (read/write, shared, overlapped), send IOCTL `0x40001CD0` to have the
connected controllers announced, then ReadFile / WriteFile. The general message format was described by TheNathannator:
https://gist.github.com/TheNathannator/bcebc77e653f71e77634144940871596

20-byte header, little-endian: device id (8), command (1), flags (1), sequence (1), 0, payload length (4), 0 (4).

| Command | Direction | What |
|---|---|---|
| 0x02 | in | arrival: device id (8), vendor id, product id, firmware… |
| 0x03 | in | status, periodic |
| 0x04 | in | descriptor |
| 0x0F | out | Razer request, 60 bytes |
| 0x10 | in | Razer reply, 60 bytes, about 8 ms after the request |
| 0x20 | in | input report |
| 0xE0 | in | focus: first byte 1 = our process is in front |

**Foreground rule:** with our window minimized requests get no reply. It is the driver's rule, not Razer's library's.

## Packet (60 bytes)

Same first 8 bytes as in PC mode (status, transaction id, remaining (2), protocol type, size, class, id), then 50 data
bytes, checksum at 58 (XOR of bytes 2..57), 0 at 59. Sizes above 50 are accepted; the reply is cut to 50 data bytes.

## Differences

- Verified set commands (2026-12-23): `00/0E`, `02/0C`, `05/08`, `07/03`, `0C/02 05 06 12 13 15 16 17`, `0F/02`, `0F/04`.
- Commands take the profile number directly, as in PC mode.
- **Profile name** `05/88`: the reply always starts at the beginning of the name, whatever the offset. So one packet:
  at most 22 characters. Written with
  `05/08`: `P, offset 0 (2), size 0x40 (2)`, 44 bytes of text (verified). Whether `05/08` respects the offset is
  unknown; never write a second part.
- **Controller name** (Xbox mode only) get `00/B4`: `0, offset (2 BE), 0, 0` -> `0, offset (2), size (2) = 0x50, UTF-16LE`.
  Here the offset works. The set command is presumably `00/34`: not observed.
- `00/93` dongle firmware: status 5 (not supported) on the cable.
- Lighting `0F/82`, `0F/84`: region 5 is used by Razer's app, region 0 answers the same.
