# M4 - DLNA playback via the radio's nav (real-device check, 2026-12-20)

Radio: Roberts Stream 93i "Roberto" at `http://10.0.0.36/fsapi`, PIN `1234`.

## Browse path confirmed

DLNA is reached through the same MP (mode 3) nav used for USB. With `nav.state=1`, the root listed:

```text
key=0 type=0 Shared media
key=1 type=0 USB playback
```

Following **Shared media** listed two servers:

```text
key=0 type=0 Plex Media Server: sonic
key=1 type=0 WIN10-DEV: bdaniel7@gmail.com:
```

A server contained Video / Music / Photos; Music contained Audio / Music Channels / Preferences;
Audio contained All Artists, By Album, By Genre, Recently Added, etc. A representative path was:

```text
Shared media -> Plex Media Server -> Music -> Audio -> Recently Added
  -> "Neagu Djuvara - ... CD 01 (2008)" -> tracks (type=1, subtype=3)
```

Every container was entered with `SET netRemote.nav.action.navigate?value=<item key>` (FS_OK).
This is the same mechanism M3 confirmed for USB folders; no DLNA-specific browse API was needed.

## Play and seek confirmed

```text
SET netRemote.nav.action.selectItem?value=0 -> FS_OK
play.info.name     -> "Argument"
play.info.duration -> 459266 ms
play.position      -> 1541 ms

SET netRemote.play.position?value=60000 -> FS_OK
play.position after ~0.8s -> 60525 ms
mode -> 3 (MP/Media player)
```

Seek again uses milliseconds; the existing `NowPlayingViewModel` seek bar needs no DLNA-specific
code.

## App changes

- `BrowseViewModel.OpenDlnaAsync()` opens MP mode, finds the **Shared media** container by name
  (not by a hardcoded key) and navigates into it. If no server folder is listed, the UI shows a
  clear error while leaving the MP root visible.
- Browse UI gained an **Open DLNA** button. Presets remain IR-only.
- Back/refresh/load-more all continue to use the shared browse service.
