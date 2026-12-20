# M0 - FSAPI Spike (Roberts Stream 93i)

Goal: confirm the exact FSAPI behavior on the real Roberts 93i and lock the node map before building the app.

## Prerequisites

- Roberts 93i powered on and connected to the same LAN/Wi-Fi as your PC.
- The radio's IP address (check the radio: *Configuration / Network / View settings* or your router's DHCP list).
- Radio PIN (default is commonly `1234` unless changed).
- Windows PowerShell (for the script) or .NET SDK 8+.

## Option A: PowerShell spike (no build)

Run from the repo root:

```powershell
# Basic probe (replace IP/PIN)
powershell -ExecutionPolicy Bypass -File .\tools\FsApiSpike.ps1 -RadioHost 192.168.1.50 -Pin 1234

# Save full report to a file
powershell -ExecutionPolicy Bypass -File .\tools\FsApiSpike.ps1 -RadioHost 192.168.1.50 -Pin 1234 -OutFile .\docs\m0-report.txt
```

The script will:
- create an FSAPI session;
- read device/mode/volume/power info;
- list valid modes (critical: captures the exact USB / DLNA / Internet Radio mode keys);
- read now-playing / position / duration nodes;
- walk the nav state (non-destructive read);
- print a summary and flag missing/failed nodes.

## Option B: Raw curl/manual checks

```sh
# 1) Create session
curl "http://<RADIO_IP>/fsapi/CREATE_SESSION?pin=1234"

# 2) Read a node (replace <SID>)
curl "http://<RADIO_IP>/fsapi/GET/netRemote.sys.caps.validModes?pin=1234&sid=<SID>"

# 3) Read current mode
curl "http://<RADIO_IP>/fsapi/GET/netRemote.sys.mode?pin=1234&sid=<SID>"

# 4) Read position/duration (while a USB/DLNA track is playing)
curl "http://<RADIO_IP>/fsapi/GET/netRemote.play.info.duration?pin=1234&sid=<SID>"
curl "http://<RADIO_IP>/fsapi/GET/netRemote.play.position?pin=1234&sid=<SID>"

# 5) Set position (seek) - ONLY while a seekable track is playing
curl "http://<RADIO_IP>/fsapi/SET/netRemote.play.position?pin=1234&sid=<SID>&value=30"
```

## What to confirm (record in m0-report)

| Item | Why it matters | How to confirm |
|---|---|---|
| FSAPI base URL / port | Client base address | `http://<ip>/fsapi` responds |
| Session create + PIN | Auth/session lifecycle | `CREATE_SESSION` returns `FS_OK` + session id |
| Valid mode keys/labels | Mode switching (USB/DLNA/IR) must not hardcode indexes | `netRemote.sys.caps.validModes` (LIST_GET_NEXT) |
| USB mode key | Play from USB | Switch to USB and read `netRemote.sys.mode` |
| DLNA/Media Player mode key | Play from DLNA servers | Switch to DLNA mode and read `netRemote.sys.mode` |
| Internet Radio mode key | Play internet radio | Switch to IR and read `netRemote.sys.mode` |
| `play.position` unit | Seek bar correctness | Compare reported value to elapsed seconds (seconds vs ms) |
| `play.info.duration` unit | Seek bar max/range | Compare to known track length |
| Seek works on USB | Required feature | `SET netRemote.play.position` moves playback |
| Seek works on DLNA | Required feature | `SET netRemote.play.position` moves playback |
| Seek on internet radio | Should be disabled | duration is 0 / node not seekable |
| Nav nodes for USB | Browse USB | `nav.state/numItems/list` while in USB mode |
| Nav nodes for DLNA server list | Browse DLNA | `nav.state/numItems/list` while in DLNA mode |
| Nav nodes for IR | Browse internet radio | `nav.state/numItems/list` while in IR mode |
| Session expiry behavior | Reconnect logic | Idle until session invalid, observe error |
| Play control values | Correct transport mapping | Test play/pause/stop/next |

## Manual scenarios to run during spike

1. **USB:** insert USB into radio, switch to USB mode, browse to a track, play it, read duration/position, seek to 30s and 60s, confirm position moves.
2. **DLNA:** switch to Media Player/DLNA, confirm server list appears, browse to a track, play, seek, confirm.
3. **Internet radio:** switch to Internet Radio, play a station, confirm duration/position behavior (expect no meaningful seek).
4. **Session expiry:** leave idle, then repeat a GET; note the error/status so the client can auto-recreate session.

## Output

- Paste/save the report as `docs/m0-report.txt`.
- Update `src/RobertsRadio.Core/FsApi/FsApiNodes.cs` with the confirmed node names/mode keys.
- Note any firmware quirks in the report (different node names, enum values, seek units).
