# Roberts 93i Remote (Android) — Plan

Plan for an Android remote-control app (UNDOK-like) for the **Roberts Stream 93i**, built with C# and **.NET for Android**. The app controls the radio over the local network using Frontier Silicon's NetRemote control API (**FSAPI**). The phone acts as a controller; audio plays on the radio.

## Technology choice (.NET, Android 6+)

**Pick: .NET for Android** (native), the supported successor to Xamarin.Android.

- **Android 6+ support:** yes. .NET for Android supports API 21+; this project targets a minimum of **API 23 (Android 6.0 Marshmallow)**.
- **Target framework:** `net10.0-android` (supported). `SupportedOSPlatformVersion` remains 23 to keep Android 6+ compatibility.
- **Why this fits:** native Android UI model (Activities/Fragments/Views), same C# and BCL, direct access to Android networking/SSDP sockets, and the FSAPI/core code ports cleanly from a Xamarin.Android design. No cross-platform UI overhead for an Android-only app.
- **Why not MAUI for this app:** .NET MAUI also supports API 21+, but adds a cross-platform abstraction that isn't needed for an Android-only remote. If iOS is wanted later, move the UI to MAUI and keep `Core` unchanged.
- **Migration note:** Xamarin support ended May 2024. .NET for Android is the supported path; keep platform code isolated so the codebase stays easy to maintain.

### Stack

| Concern | Choice | Rationale |
|---|---|---|
| App | .NET for Android, native UI (`net10.0-android` supported target; also builds `net8.0-android` for legacy compatibility) | Supported, native, Android 6+ |
| Min/target | `minSdkVersion` 23 (Android 6.0) / `targetSdk` latest installed | Meets Android 6+ requirement |
| Core library | `net8.0` class library (or `netstandard2.1` for max portability) | Portable FSAPI/protocol logic |
| MVVM | `CommunityToolkit.Mvvm` (or lightweight hand-rolled) | Testable viewmodels, thin UI |
| HTTP/FSAPI | `HttpClient` + `System.Xml.Linq` (`XDocument`) | FSAPI responses are XML; no heavy deps |
| Discovery | Custom SSDP (UDP multicast) + manual IP fallback | FS devices advertise via SSDP |
| DI / logging | `Microsoft.Extensions.DependencyInjection` / `Logging` | Clean wiring, diagnosable |
| JSON (settings/cache) | `System.Text.Json` | Persist last device, presets cache |
| Settings | Android preferences / secure storage (or JSON in app data) | Store PIN and last device; avoid Xamarin.Essentials dependency |
| Async | `async`/`await` everywhere, `CancellationToken` | Responsive UI, cancellable network calls |

### Android project config

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <!-- SDK 9+ builds the supported target; SDK 8 builds the legacy target. -->
    <TargetFrameworks Condition="$([MSBuild]::VersionLessThan('$(NETCoreSdkVersion)', '9.0'))">net8.0-android</TargetFrameworks>
    <TargetFrameworks Condition="$([MSBuild]::VersionGreaterThanOrEquals('$(NETCoreSdkVersion)', '9.0'))">net10.0-android</TargetFrameworks>
    <SupportedOSPlatformVersion>23</SupportedOSPlatformVersion> <!-- Android 6.0+ -->
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <CheckEolTargetFramework>false</CheckEolTargetFramework>
    <NoWarn>$(NoWarn);NETSDK1202</NoWarn>
    <ApplicationId>com.yourname.robertsremote</ApplicationId>
  </PropertyGroup>
</Project>
```

Build toolchain: .NET SDK + Android workload (`dotnet workload install android` or `dotnet workload restore`). Build both targets with:

```powershell
powershell -ExecutionPolicy Bypass -File .\build\build-android.ps1
# supported target only: append -SupportedOnly
# legacy target only:   append -Net8Only
```

The script uses the current SDK (9+) for `net10.0-android` and `build/net8/global.json` (SDK 8.0.417) for `net8.0-android`. `NETSDK1202` is suppressed for the legacy build; Java SDK validation warnings are non-fatal for compile, but set `JavaSdkDirectory` to a valid JDK for packaging/deploy.

## 1. Scope and assumptions

**Goal:** control playback on a Roberts Stream 93i from an Android phone. The radio renders audio; the app sends FSAPI commands.

**In-scope features (v1)**
- Discover/connect to a Roberts 93i on the local network and maintain an FSAPI session.
- Play audio from a **USB drive attached to the radio** (browse + play + seek).
- Play audio from **remote DLNA/UPnP media servers** on the network (browse + play + seek), rendered by the radio.
- Play **internet radio** stations (browse/search/presets + play).
- Now-playing view with transport controls and a seek bar (where the source supports it).

**Assumptions / constraints (confirm early)**
- Roberts 93i exposes FSAPI over HTTP (typical: `http://<radio-ip>:80/fsapi`).
- Default PIN is commonly `1234` but must be user-configurable.
- "Local USB drive" = USB storage plugged into the radio, controlled via FSAPI navigation (not the phone's storage).
- DLNA playback is browsed/controlled through the radio's own FSAPI navigation (the radio discovers servers and acts as renderer), matching UNDOK behavior; the app does not implement a phone-side DLNA renderer/push stack.
- The phone and radio must be on the same LAN/Wi-Fi.

## 2. Solution structure

```
RobertsRadio.sln
  src/
    RobertsRadio.Core/                 (net8.0 class library - portable)
      FsApi/
        IFsApiClient.cs                (typed FSAPI operations)
        FsApiClient.cs                 (HTTP, session, GET/SET/LIST_GET_NEXT)
        FsApiSession.cs                (sid/pin lifecycle)
        FsApiResponseParser.cs         (XML -> typed values)
        FsApiNodes.cs                  (node-name constants / node map)
        FsApiExceptions.cs
      Discovery/
        IDeviceDiscovery.cs
        SsdpDiscovery.cs               (UDP M-SEARCH, parse LOCATION)
        RadioDevice.cs                 (name, ip, fsapi base url)
      Models/
        Mode.cs                        (InternetRadio, Usb, Dlna/MediaPlayer, etc.)
        PlayStatus.cs, NavItem.cs, NavState.cs, NowPlaying.cs, Preset.cs
      Services/
        IRadioConnectionService.cs     (connect, reconnect, session keepalive)
        IPlaybackService.cs            (play/pause/stop/next/prev/seek)
        IBrowseService.cs              (mode-aware navigation stack)
        IInternetRadioService.cs
        IUsbService.cs
        IDlnaService.cs
      ViewModels/
        ConnectionViewModel.cs
        NowPlayingViewModel.cs
        BrowseViewModel.cs
        SettingsViewModel.cs
    RobertsRadio.Android/              (.NET for Android app)
      Activities/Fragments/            (single-Activity + Fragments or Activities)
      Adapters/                        (RecyclerView adapters)
      Services/                        (Android services as needed)
      DI/                              (composition root)
      Resources/
  tests/
    RobertsRadio.Core.Tests/           (NUnit/xUnit; mock HttpMessageHandler)
```

**Rule:** all FSAPI/protocol logic lives in `Core`; the Android project contains only UI, Android permissions, and platform wiring. This keeps logic unit-testable and portable (e.g. to .NET MAUI later).

## 3. FSAPI integration design

### 3.1 Discovery
- Send SSDP M-SEARCH (UDP `239.255.255.250:1900`) for the Frontier Silicon service type (commonly `urn:schemas-frontier-silicon-com:fs_reference:1`); also accept responses whose `ST` matches known FS vendor types.
- Fetch the device description XML from the SSDP `LOCATION` URL; read friendly name and the `webfsapi`/base URL (or derive `http://<ip>/fsapi`).
- Expose results as a list/stream; support **manual IP entry** and remember the last device.
- Android permissions: `INTERNET`, `ACCESS_WIFI_STATE`, `CHANGE_WIFI_MULTICAST_STATE` (hold multicast lock during discovery).

### 3.2 Session & transport
- `CREATE_SESSION`: `GET {base}/CREATE_SESSION?pin={pin}` -> parse `<sessionId>`. Store per device.
- All subsequent calls include `pin={pin}&sid={sessionId}`.
- Handle session expiry (FSAPI error / invalid session): transparently re-create session once, then retry the request.
- Implement:
  - `Get(node)` -> typed value (`string`/`int`/`bool`/`enum`).
  - `Set(node, value)` -> success/fail.
  - `ListGetNext(node, maxItems, from)` / navigation list reads for browse menus.
- Parse the standard FSAPI XML envelope (`<fsapiResponse><status>FS_OK</status><value>...</value>...`); map status codes to exceptions.
- Use timeouts (e.g. 5s), cancellation, and a small retry for transient network errors. Serialize requests per device (or limit concurrency) to avoid overloading the radio.

### 3.3 Key FSAPI nodes (confirm against 93i firmware)

Make node names constants in a node map and verify against the real 93i (node names/enum values can vary by firmware).

- **Power/mode:** `netRemote.sys.power`, `netRemote.sys.caps.validModes`, `netRemote.sys.mode`, `netRemote.sys.info.friendlyName`.
- **Playback:** `netRemote.play.status`, `netRemote.play.control`, `netRemote.play.info.name`, `netRemote.play.info.text`, `netRemote.play.info.artist`, `netRemote.play.info.album`, `netRemote.play.info.graphicUri`, `netRemote.play.info.duration`, `netRemote.play.position`, `netRemote.play.shuffle`, `netRemote.play.repeat`, `netRemote.play.frequency`.
- **Volume:** `netRemote.sys.audio.volume`, `netRemote.sys.audio.mute`.
- **Navigation (USB/DLNA/IR menus):** `netRemote.nav.state`, `netRemote.nav.status`, `netRemote.nav.numItems`, `netRemote.nav.list`, `netRemote.nav.action.navigate`, `netRemote.nav.action.selectItem`, `netRemote.nav.caps`, `netRemote.nav.errorStr`.
- **Presets (internet radio):** `netRemote.nav.presets` / `netRemote.play.addPreset` (firmware-dependent).

> Note: exact node names and enum values differ slightly by firmware. Verify with a real-device trace (see §7).

### 3.4 Polling / state updates

FSAPI is request/response (no push). Use polling with backoff:
- **Now playing + status + position:** every 1s while on the Now Playing screen / playing; 5s when paused/backgrounded.
- **Volume/mode:** on change + slow poll (5-10s).
- Stop polling when the app is backgrounded (Android lifecycle) to save battery and radio load; resume on foreground.

## 4. Feature designs

### 4.1 Connect / device management
- First launch: discovery screen -> pick device or enter IP -> enter PIN -> create session -> read friendly name/modes -> land on Now Playing.
- Persist last device + PIN (secure storage). On app start, attempt silent reconnect; fall back to discovery.
- Handle "radio offline" gracefully (retry with exponential backoff, clear status).

### 4.2 Now Playing (shared across all modes)
- Shows: artwork, station/track name, artist/album/text, source mode, elapsed/duration.
- Controls: play/pause, stop, previous/next (enabled per mode/caps), volume/mute.
- **Seek bar (seek in audio files):** enabled only when `duration > 0` and the source is seekable (USB/DLNA file playback).
  - Read `netRemote.play.position` and `netRemote.play.info.duration`.
  - On user scrub: debounce, then `SET netRemote.play.position = <seconds>`.
  - While dragging, pause position polling to avoid thumb jump; resume on release.
  - For live internet radio (`duration == 0` / not seekable) hide or disable the seek bar.
- Confirm whether `position` is seconds or milliseconds on the 93i and normalize in one place.

### 4.3 Play from local USB drive (radio-attached)
1. Switch mode: `SET netRemote.sys.mode` to the USB/Local-Music mode key (resolve by reading `validModes` and matching the USB label/key; do not hardcode the index).
2. Browse: reset/enter USB root via nav API (`nav.action.navigate` / select). Show folders and tracks (`nav.list`, paged).
3. Navigate folders by pushing onto a local back-stack mirroring nav state; support back/up.
4. Select a track (`nav.action.selectItem`) to start playback.
5. Support next/previous within a container where supported.
6. Seek: use `play.position` as in §4.2 (USB files report duration/position).

Edge cases: USB not present (mode unavailable / nav error) -> clear message; large folders -> paged list fetch.

### 4.4 Play from remote DLNA servers
1. Switch mode to Media Player/DLNA mode (resolve via `validModes`).
2. Browse the DLNA server list exposed by the radio's nav API (the radio discovers servers; the app browses *through the radio's* nav nodes).
3. Navigate server -> containers -> items; select an item to play on the radio.
4. Seek via `play.position` for seekable tracks (same as USB).

Edge cases: no servers found; server disappears; unsupported format (surface `nav.errorStr`/play status).

### 4.5 Play from internet radio
1. Switch mode to Internet Radio.
2. Browse the radio's IR menu (local stations, locations/genres, search if exposed, presets/favorites) via nav API.
3. Select a station to play; display station name/text/artwork/bitrate where available.
4. Presets: list presets; play preset; (optional v1.1) add current station to preset.
5. Seek disabled for live streams (no duration).

### 4.6 Shared browse component
Implement one `BrowseViewModel`/`BrowseService` operating on the FSAPI nav model (state machine: idle/navigating/list-ready/end), parameterized by mode. This avoids duplicating logic across USB/DLNA/IR:
- `OpenMode(mode)` -> set mode, wait for nav ready.
- `RefreshList()` / `LoadMore()` (paged).
- `Select(item)` -> navigate into container or trigger playback.
- `Back()` -> navigate up / restore previous container.
- Map FSAPI nav item types (container/playable) to UI rows.

## 5. Android UI plan

1. **Device/Connect screen** - discovered devices list, manual IP entry, PIN field, connect button, last-used device.
2. **Main screen (bottom nav or tabs):** Now Playing | Browse | Presets (optional) | Settings.
3. **Now Playing** - artwork, metadata, seek bar + elapsed/duration, transport + volume.
4. **Browse** - current mode selector (USB / DLNA / Internet Radio), breadcrumb/path, list of folders/items, loading/empty/error states.
5. **Settings** - device/PIN, polling interval (advanced), about/log export.

UX notes: keep transport controls reachable; show buffering/play state clearly; disable seek when not applicable; handle rotation (ViewModel retains state).

## 6. Key implementation details & risks

- **Mode key resolution:** do not hardcode mode IDs; read `netRemote.sys.caps.validModes` and map by name/key at runtime (firmware varies).
- **Nav correctness:** FSAPI nav is stateful (wait for `nav.state` ready between actions). Wrap nav operations in a single-flight queue with timeouts.
- **Seek units:** confirm whether `position` is seconds or milliseconds on the 93i; normalize in one place.
- **Threading:** FSAPI calls off the UI thread; marshal updates to the main thread. Cancel in-flight polls on screen change.
- **Network:** requires same Wi-Fi/LAN as the radio; handle Wi-Fi loss; no internet required for USB/DLNA control.
- **Security:** PIN stored via secure storage; app is LAN-only; no telemetry.
- **.NET for Android compatibility:** keep all FSAPI logic in `Core`; avoid Xamarin.Essentials; use platform APIs or small helpers for preferences/secure storage.
- **Interop:** FSAPI is an undocumented-but-widely-used API; verify behavior against the actual device and handle firmware quirks.

## 7. Verification & testing plan

1. **Real-device spike (first):** capture/confirm FSAPI nodes on the actual 93i (mode keys, nav flow, seek node behavior for USB and DLNA, session timeout). Use a simple script or curl/Postman against `http://<ip>/fsapi/`.
2. **Unit tests (Core):** XML parsing, session retry-on-expiry, mode resolution, nav state machine, seek clamp/debounce logic (mock `HttpMessageHandler`).
3. **Integration/manual (on device + radio):**
   - Discover radio; connect with correct/incorrect PIN.
   - USB: browse folders, play track, seek forward/back, next/prev, pause/resume, unplug USB.
   - DLNA: browse server, play track, seek, server unavailable.
   - Internet radio: browse, play station, confirm seek disabled, presets play.
   - Background/foreground, network drop/reconnect, session expiry.
4. **Performance:** poll rate acceptable, no UI jank, no leaked multicast lock/wake locks.

## 8. Delivery milestones

1. **M0 - Spike/proof (1-2 days):** confirm FSAPI endpoints on the Roberts 93i (session, modes, nav, position). Produce a node map.
2. **M1 - Core + connect (2-3 days):** solution skeleton, FSAPI client/session, SSDP discovery, connect screen, Now Playing (metadata + transport + volume).
3. **M2 - Internet radio (1-2 days):** mode switch, IR browse/presets, play.
4. **M3 - USB playback + seek (2-3 days):** USB browse, play, position/duration polling, seek bar.
5. **M4 - DLNA playback + seek (2 days):** DLNA browse via radio nav, play, seek (reuses M3).
6. **M5 - Hardening (1-2 days):** reconnect, error states, lifecycle/polling tuning, tests, packaging.

**MVP = M0-M3** (connect + internet radio + USB with seek). DLNA (M4) follows on the same browse/play infrastructure.

**Status:** M0-M5 are implemented. M2 added the shared `IBrowseService`/`BrowseViewModel` for FSAPI nav plus Internet Radio browse/presets (`docs/m2-report.md`). M3 added USB/Media Player browse: nav must be activated with `nav.state=1`, folders are entered via `nav.action.navigate?value=<item key>`, playable rows use `selectItem`, and back replays the container path (`docs/m3-report.md`). M4 reuses that flow for DLNA via the radio's "Shared media" MP folder (`docs/m4-report.md`). Seek uses milliseconds end-to-end. M5 hardened sessions/reconnect, adaptive polling, error surfacing and Android lifecycle (`docs/m5-report.md`). Both Android targets build and 18 core tests pass.

## 9. Deliverables

- `RobertsRadio.slnx` with `Core` (`net8.0`) + spike tool + test project + Android app (`net10.0-android` and `net8.0-android`, min API 23).
- `src/RobertsRadio.Core/FsApi/FsApiNodes.cs` node-map, to be verified/updated from the M0 spike.
- M0 spike tooling: `tools/FsApiSpike.ps1` (PowerShell) and `tools/RobertsRadio.Spike` (.NET console).
- This README + `docs/m0-spike.md` documenting required radio settings, PIN, and how to run the spike.

## 10. Recommended next step

The deployable Release APK is `deploy/RobertsRadio-0.1.0.apk` (see `deploy/README.md` for install command and checksum). Install it on a phone connected to the same LAN as the 93i and smoke-test the UI:
connect/reconnect, Internet Radio stations/presets, USB folders/seek, DLNA "Shared media" browse,
and background/foreground polling. For packaging/deploy, set a valid `JavaSdkDirectory` to remove
the nonfatal JDK validation warnings.
