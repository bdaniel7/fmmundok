# M3 - USB / Media Player playback (real-device check, 2026-12-20)

Radio: Roberts Stream 93i "Roberto" at `http://10.0.0.36/fsapi`, PIN `1234`.

## Critical finding: nav must be activated

While in MP mode (3) with a USB track playing, `netRemote.nav.state` was `0` and all nav nodes
(`status`, `numItems`, `errorStr`, `nav.list`) returned `FS_NODE_BLOCKED`.

```text
SET netRemote.nav.state?value=1  -> FS_OK
GET netRemote.nav.state          -> 1
LIST_GET_NEXT netRemote.nav.list -> FS_OK
  key=0 type=0 Shared media
  key=1 type=0 USB playback
```

So `BrowseService.OpenAsync` now always sets `nav.state=1` after switching mode.

## Container navigation

- `SET netRemote.nav.action.selectItem?value=<container key>` returns `FS_FAIL` for folders.
- `SET netRemote.nav.action.navigate?value=<item key>` enters that folder:
  - `value=0` from the root entered **Shared media** (DLNA server list).
  - `value=1` from the root entered **USB playback** (Boot, FILME, mp3 files).
  - `value=0` inside USB playback entered the **Boot** folder.

`nav.action.navigate` therefore takes the nav item key. No reliable "up" action is exposed on this
firmware, so `BackAsync()` resets `nav.state` and replays the remaining container keys. This keeps
the radio's nav position aligned with the app's breadcrumb.

## Playable items and seek

```text
SET netRemote.nav.action.selectItem?value=5 -> FS_OK
play.info.name -> "Cursa de soareci"
play.info.duration -> 3533988 ms
play.position -> 1947 ms

SET netRemote.play.position?value=60000 -> FS_OK
play.position after ~0.7s -> 60411 ms
```

Seek in milliseconds is reconfirmed. The existing seek bar and scrub handling in
`NowPlayingViewModel` use ms end-to-end, so no UI change was required.

## App changes driven by this probe

- `IRadioService.SetNavStateAsync(bool)` added; `BrowseService` activates nav on open.
- Folders use `nav.action.navigate?value=<key>`; only playable rows use `selectItem`.
- Back replays container keys instead of guessing a back value.
- Browse screen gained an **Open USB / Media Player** button and source-aware presets button.
