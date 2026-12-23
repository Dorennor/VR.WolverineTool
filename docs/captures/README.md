# Raw exchanges with the controller

Our own recordings of the bytes on the wire, kept as the evidence behind the protocol documents.
The serial number and device ids are replaced with made-up ones, so the checksum of the serial number reply doesn't match.

| File | What |
|---|---|
| `xbox-mode-connect-name-active-vibrate.txt` | Xbox mode: connecting, reading and writing the controller name, setting the active slot, rumble. Input reports (0x20) removed |
| `pc-mode-before-synapse.txt` | PC mode: every setting of all four slots, 2026-12-13 |
| `pc-mode-after-synapse.txt`, `pc-mode-after-synapse-2.txt` | The same after changing settings in Synapse 4 |
| `xbox-mode-slot-4.json` | Xbox mode: values of slot 4 before the write test |
