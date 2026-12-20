# M5 - Hardening (2026-12-20)

## Session expiry / reconnect

- `FsApiClient` now treats `FS_INVALID_SESSION`, `FS_SESSION_EXPIRED`, any status containing
  `SESSION`/`SID`, plus `FS_FAIL`/`FS_PACKET_BAD`, as a stale-session signal. It re-creates the
  session once and retries GET, SET and LIST_GET_NEXT requests.
- `RadioConnectionService` remembers the last device and PIN, adds `LastDevice` and
  `ReconnectAsync()`, and reuses them for a fresh session. The main screen now has a **Reconnect**
  button; reconnecting discards only per-session state and re-reads the friendly name.
- HttpClient lifetime: one `HttpClient` is registered in DI and shared for the app lifetime. Each
  reconnect creates a new `FsApiClient` (pin/sid/semaphore) around that shared `HttpClient`; neither
  `FsApiClient` nor disconnect/reconnect disposes the shared instance. `RadioConnectionService`
  disposes its own HttpClient only if it created one.
- `ConnectionViewModel` and `NowPlayingViewModel` expose reconnect commands and surface failures
  in their status/error text.

## Polling and errors

- Now-playing polling is adaptive instead of a fixed 1s timer:
  - 1s for seekable (USB/DLNA) playback,
  - 3s for live/non-seekable sources,
  - 5s when disconnected or after an error.
- Mode is re-read only every tenth poll and on every source switch, reducing FSAPI load while
  keeping mode changes responsive from Browse.
- Scrubbing still suppresses position updates while the user drags the seek bar.

## Android lifecycle

- Polling stops in `OnPause()` and resumes in `OnResume()`.
- `MainActivity` and `BrowseActivity` now unsubscribe from singleton ViewModel `PropertyChanged`
  events in `OnDestroy()`, avoiding duplicate UI callbacks after activity recreation.

## Verification

- `dotnet test .\tests\RobertsRadio.Core.Tests\RobertsRadio.Core.Tests.csproj -v minimal`
  → **18 passed** (added session-expiry tests for GET/LIST and reconnect tests).
- `powershell -ExecutionPolicy Bypass -File .\build\build-android.ps1`
  → `net10.0-android` and `net8.0-android` both build successfully.

Packaging/deploy still requires a valid `JavaSdkDirectory`; the current JDK reports harmless
validation warnings but does not block compile.
