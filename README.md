# Roberts Radio (Android)

Android remote-control app for the **Roberts Stream 93i**, built with C# and **.NET for Android**. The app controls the radio over the local network using Frontier Silicon's NetRemote control API (**FSAPI**). The phone acts as a controller; audio plays on the radio.

## Features

- **Connect to radio** on local LAN (manual host/IP + PIN), remembers last radio, auto-reconnect on startup.
- **Power control**: shows radio standby/on state and can power the radio on/off from the home radio row and the player header.
- **Sleep timer** (Internet Radio, FM, USB/DLNA player): choose 5/10/15/30/45/60 minutes; when it expires the app sends Stop and powers the radio off.
- **Now Playing**: station/track metadata, artwork (when available), play status, volume control/mute, and stream details (URL/bitrate/format when exposed by firmware).
- **Transport controls**: Play/Pause toggle and Stop, with mode-aware behavior for the Roberts 93i FSAPI quirks.
  - Internet Radio: no real pause; Stop stops the stream; Play resumes correctly after IR stopped-idle state.
  - USB/Media Player (DLNA/USB files): Play/Pause supported; Stop uses Pause where firmware rejects Stop.
  - FM: Play/Next/Previous scan; Pause/Stop not exposed.
- **Internet Radio**: browse stations, play selected station, presets list/select.
- **USB / Media Player**: browse folders/files on radio-attached USB, select file to play, file-details screen, seek bar for seekable tracks.
- **DLNA / shared media**: browse media servers exposed by the radio's Media Player navigation and play tracks (same browse/play infrastructure as USB), with a dedicated “No DLNA servers found” empty screen and retry button.
- **FM mode**: switch to FM, scan/previous/next, and list/select FM presets. If the radio/FSAPI provides a station name (e.g. RDS), the app remembers it locally and shows it next to the preset frequency.
- **Mode switching**: Internet Radio, USB, DLNA/Shared media, FM from the menu.
- **Network settings** (menu → Network settings): view the radio's current Wi-Fi, IP, DNS, and MAC details; scan for Wi-Fi networks and connect (prompting for the password when required), connect to a hidden SSID, use WPS, switch between DHCP and static IP, and enable/disable wired Ethernet. Wi-Fi passphrases are RSA-encrypted with the radio's public key; changes are staged and then committed (`netRemote.sys.net.commitChanges`) after a confirmation warning, because invalid settings can take the radio off Wi-Fi.
- **Radio settings** (menu → Radio settings): change the friendly name shown by the radio, equalizer preset, the radio's own hardware sleep timer (in minutes; readback shows remaining time), 12/24-hour clock format, and mute.
- **Android 6+ support**: `minSdkVersion 23` (Android 6.0 Marshmallow), universal APK (arm/arm64/x86/x64).

## How it works

- Uses FSAPI over HTTP: `http://<radio-ip>/fsapi` with a PIN session (`CREATE_SESSION?pin=...`, then `sid` on requests).
- All FSAPI/protocol logic is in `RobertsRadio.Core`; the Android project contains UI and Android wiring.
- FSAPI is request/response (no push), so the app polls now-playing/volume state with adaptive intervals and pauses polling when backgrounded.
- Mode keys are resolved from the radio's `netRemote.sys.caps.validModes` (not hardcoded), with FSAPI numeric mode IDs used for `SET`.

### Known 93i / FSAPI notes

- Radio used for verification: Roberts Stream 93i, firmware version ir-mmi-FS2026-0500-0041-RD93i_V2.10.13c.EX67611-V1.29.
- `LIST_GET_NEXT` start parameter is the last item key (exclusive). End-of-list can appear as `FS_FAIL`/empty next page.
- Nav folders use `nav.action.navigate`; playable items use `nav.action.selectItem`. Nav must be activated (`nav.state=1`) for browsing.
- Seek/position/duration are handled as milliseconds.
- A stale FSAPI session can return bare HTTP 404; the client recreates the session and retries once.
- Internet Radio on this firmware reports status `6` after Stop; `play.control=1` does not resume from that state, while `play.control=0` resumes playback. The app handles this.
- Music Player rejects real Stop (`control=0`) on this firmware; Pause is used.
- Network changes must be staged with the `netRemote.sys.net.*` SET nodes and then applied with `netRemote.sys.net.commitChanges=1`; Wi-Fi passphrases are sent as lowercase hex of RSA PKCS#1 v1.5 ciphertext using `netRemote.sys.rsa.publicKey`, SSIDs are hex-encoded UTF-8, and IPv4 values are u32 big-endian dotted quads. When committing a network change the radio can switch networks before replying, so a lost HTTP response is treated as success and the UI warns before applying.
- `netRemote.sys.sleep` is the radio's own sleep countdown in seconds; `netRemote.sys.clock.mode` is `0` for 12-hour and `1` for 24-hour.

## Solution structure

```
RobertsRadio.slnx
  src/
    RobertsRadio.Core/        net8.0 portable FSAPI client, models, services, viewmodels
    RobertsRadio.Android/     .NET for Android app (net10.0-android; also net8.0-android)
  tests/
    RobertsRadio.Core.Tests/  Core unit tests
  build/                      build/package scripts
  deploy/                     packaged APK + install notes
  docs/                       spike/implementation notes
  tools/                      FSAPI spike tools
```

## Build

Requirements: .NET SDK with Android workload (`dotnet workload install android` / `dotnet workload restore`). For packaging, use a valid JDK (e.g. Microsoft OpenJDK 21).

```powershell
# Build Android targets
powershell -ExecutionPolicy Bypass -File .\build\build-android.ps1

# Run core tests
dotnet test .\tests\RobertsRadio.Core.Tests\RobertsRadio.Core.Tests.csproj -v minimal

# Package Release APK to deploy/RobertsRadio-0.7.0.apk
powershell -ExecutionPolicy Bypass -File .\build\package-android.ps1 -OutputName RobertsRadio-0.7.0.apk
```

The Android project targets `net10.0-android` (supported) and can also build `net8.0-android` with SDK 8 via `build/net8/global.json`. Minimum Android version remains API 23.

## Install

See [`deploy/README.md`](deploy/README.md) for the packaged APK, checksum, and adb install commands.

Quick install:

```powershell
adb install -r .\deploy\RobertsRadio-0.7.0.apk
```

The phone and Roberts 93i must be on the same LAN.

## Diagnostics

Minimal diagnostics are written to logcat under tag `RobertsRadio` (no startup/DI/filesystem logging side effects):

```powershell
adb logcat -v time -s RobertsRadio:I AndroidRuntime:E
```



