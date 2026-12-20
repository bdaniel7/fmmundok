# M2 - Internet Radio (real-device check, 2026-12-20)

Radio: Roberts Stream 93i "Roberto" at `http://10.0.0.36/fsapi`, PIN `1234`.

## Confirmed on device

- Current mode was already `0` (`IR`); `SET netRemote.sys.mode=0` still returns `FS_OK`.
- `LIST_GET_NEXT netRemote.nav.presets/-1?maxItems=3` returns `FS_OK` with keyed preset rows:
  - `0` RadioCafe Romania, `1` Magic FM, `2` Radio Itsy Bitsy.
- `SET netRemote.nav.action.selectPreset?value=0` returns `FS_OK` and playback changed from
  "Magic FM" to "Radio Cafe Romania". Preset playback is confirmed on this firmware.
- `LIST_GET_NEXT netRemote.nav.list/-1?maxItems=10` in IR mode returned `FS_OK` with 10 playable
  station rows (`type=1`, `subtype=1`), e.g. `5` Magic FM.
- `SET netRemote.nav.action.selectItem?value=5` returns `FS_OK` and playback changed to "Magic FM".
  IR browse/play through the shared nav list is confirmed.
- `netRemote.nav.state` was `1` while the station list was readable; `netRemote.nav.errorStr` was empty.

## Still unverified

- `nav.action.navigate` values (`0` = back, `1` = into selected item) are based on the common FSAPI
  convention. The IR root list contained only playable stations, so no container was available to
  test "into". Verify in M3 when USB folders are present.
- IR live streams still report `duration=0`/`position=0`; keep seek disabled (already handled).
