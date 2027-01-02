# Deployment package

`RobertsRadio-0.7.0.apk` is the Release build of the supported `net10.0-android` target.

- Package: `com.bdaniel7.robertsradio`
- Version: `0.7.0` (version code `2`)
- Min SDK: 23 (Android 6.0)
- Target SDK: 36
- Signed with the standard Android debug certificate (`CN=Android Debug`) so it can be sideloaded with `adb`.
- Size: 22,549,215 bytes
- SHA-256: `FA02B43DDF92E8EDA28A91EBC65235001F600A3A8848A5074A0E59A19227D7D2`
- Universal APK with `armeabi-v7a`, `arm64-v8a`, `x86`, and `x86_64` native libraries, so it installs on 32-bit and 64-bit Android 6+ devices.

## Features in this build

- Connect/reconnect to Roberts Stream 93i over FSAPI (LAN), remembers last radio, auto-connect on startup; a manually entered IP/PIN always takes precedence over SSDP discovery results.
- Power on/off control with standby state (home radio row and player header; green/red status dot).
- Sleep timer (5/10/15/30/45/60 min) for Internet Radio, FM, and audio player modes; on expiry sends Stop then powers radio off.
- Internet Radio browse/play/presets.
- USB/Media Player browse/play, file details, seek for seekable tracks.
- DLNA/shared media browse/play via radio Media Player navigation, including a dedicated no-servers empty screen with retry.
- FM mode with scan/next/previous controls and FM presets list/select.
- Volume/mute, now-playing metadata/artwork, and stream info when exposed by firmware.
- Mode-aware transport handling for 93i quirks (IR stop-idle resume, MP stop-as-pause, FM no pause/stop).
- **Network settings** (menu → Network settings): read current Wi-Fi/IP/DNS/MAC status, scan and connect to Wi-Fi networks (including hidden SSIDs), WPS, switch between DHCP and static IP, enable/disable wired Ethernet. Wi-Fi passphrases are encrypted with the radio's RSA public key, and changes are staged then committed with a confirmation warning (radio may drop off Wi-Fi while switching).
- **Radio settings** (menu → Radio settings): change the radio's friendly name, equalizer preset, hardware sleep timer (uses the radio's own `netRemote.sys.sleep` counter), 12/24-hour clock format, and mute.

## Diagnostics

The app writes minimal diagnostics to logcat under tag `RobertsRadio`: activity lifecycle
events and now-playing polling failures. Logging is logcat-only - it does not touch startup,
dependency injection, or the filesystem.

To capture logs with the device attached:

```powershell
adb logcat -v time -s RobertsRadio:I AndroidRuntime:E
```

## Install

With the device connected and USB debugging enabled:

```powershell
adb install -r .\deploy\RobertsRadio-0.7.0.apk
```

If a different signed build is already installed, uninstall first:

```powershell
adb uninstall com.bdaniel7.robertsradio
adb install .\deploy\RobertsRadio-0.7.0.apk
```

The phone and Roberts 93i must be on the same LAN. Default radio address/PIN are `10.0.0.36` /
`1234`.

## Rebuild

```powershell
dotnet publish .\src\RobertsRadio.Android\RobertsRadio.Android.csproj -c Release -f net10.0-android -p:JavaSdkDirectory="C:\Program Files\Microsoft\jdk-21.0.13.102-hotspot" -v minimal
Copy-Item -Force .\src\RobertsRadio.Android\bin\Release\net10.0-android\publish\com.bdaniel7.robertsradio-Signed.apk .\deploy\RobertsRadio-0.7.0.apk
```
