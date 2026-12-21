namespace RobertsRadio.Core.FsApi;

/// <summary>
/// FSAPI (Frontier Silicon NetRemote) node names and known values.
/// Verified partially against Roberts Stream 93i "Roberto" (ir-mmi-FS2026-0500-0041-RD93i_V2.10.13c.EX67611-V1.29)
/// on 2026-12-20 via M0 spike. Re-confirm after firmware updates.
/// </summary>
public static class FsApiNodes
{
    public static class Sys
    {
        public const string POWER = "netRemote.sys.power";                 // GET => u8 (1 observed)
        public const string STATE = "netRemote.sys.state";                 // GET => u8 (0 observed)
        public const string FRIENDLY_NAME = "netRemote.sys.info.friendlyName"; // GET => c8_array
        public const string RADIO_ID = "netRemote.sys.info.radioId";       // GET => c8_array (MAC-like)
        public const string VERSION = "netRemote.sys.info.version";       // GET => c8_array

        public static class Mode
        {
            public const string CURRENT = "netRemote.sys.mode";           // GET => u32 mode id (e.g. 3 = Music player)
            // NOTE: on this 93i firmware there is no readable mode node; resolve via validModes list.
            public const string READABLE = "netRemote.sys.mode.readable"; // NOT PRESENT on 93i (HTTP 404)
            // NOTE: validModes is LIST_GET_NEXT only on this 93i; GET returns FS_NODE_DOES_NOT_EXIST.
            public const string VALID_MODES = "netRemote.sys.caps.validModes";
        }

        public static class Audio
        {
            public const string VOLUME = "netRemote.sys.audio.volume";    // GET => u8
            public const string MUTE = "netRemote.sys.audio.mute";        // GET => u8
            public const string EQ_PRESET = "netRemote.sys.audio.eqPreset";
            public const string VOLUME_STEPS = "netRemote.sys.caps.volumeSteps"; // NOT PRESENT on 93i

            // Volume range on the Roberts 93i.
            public const int VOLUME_MIN = 0;
            public const int VOLUME_MAX = 32;
        }

        public static class Net
        {
            public const string WLAN_CONNECTED = "netRemote.sys.net.wlan.connectedSSID";
            public const string IP_ADDRESS = "netRemote.sys.net.ipConfig.address";
        }
    }

    public static class Play
    {
        public const string STATUS = "netRemote.play.status";     // u8
        public const string CONTROL = "netRemote.play.control";   // u8
        public const string CAPS = "netRemote.play.caps";         // u32
        public const string POSITION = "netRemote.play.position"; // u32, MILLISECONDS (confirmed on 93i USB playback)
        public const string FREQUENCY = "netRemote.play.frequency";
        public const string SHUFFLE = "netRemote.play.shuffle";   // u8 (present on 93i)
        public const string REPEAT = "netRemote.play.repeat";     // u8 (present on 93i)
        public const string RATE = "netRemote.play.rate";

        public static class Info
        {
            public const string NAME = "netRemote.play.info.name";
            public const string TEXT = "netRemote.play.info.text";
            public const string ARTIST = "netRemote.play.info.artist";
            public const string ALBUM = "netRemote.play.info.album";
            public const string GRAPHIC_URI = "netRemote.play.info.graphicUri";
            public const string DURATION = "netRemote.play.info.duration"; // u32, MILLISECONDS (confirmed on 93i USB playback)

            // Optional on newer firmware: the 93i returns FS_NODE_DOES_NOT_EXIST for all three.
            public const string URL      = "netRemote.play.info.url";
            public const string BITRATE  = "netRemote.play.info.bitrate";
            public const string FORMAT   = "netRemote.play.info.format";
        }
    }

    public static class Nav
    {
        public const string STATE = "netRemote.nav.state";      // GET u8; SET 1 to activate nav, 0 to leave (confirmed on 93i)
        public const string STATUS = "netRemote.nav.status";    // observed FS_NODE_BLOCKED when idle
        public const string NUM_ITEMS = "netRemote.nav.numItems"; // observed FS_NODE_BLOCKED when idle
        public const string CAPS = "netRemote.nav.caps";        // observed FS_OK
        public const string ERROR_STR = "netRemote.nav.errorStr";
        public const string LIST = "netRemote.nav.list";        // LIST_GET_NEXT; observed BLOCKED when idle

        public static class Action
        {
            public const string NAVIGATE = "netRemote.nav.action.navigate";   // value = nav item key; entering a container (confirmed M3)
            public const string SELECT_ITEM = "netRemote.nav.action.selectItem"; // BLOCKED when not in nav
        }

        public static class Presets
        {
            public const string LIST = "netRemote.nav.presets"; // LIST_GET_NEXT; FS_OK with 10 items in IR mode on 93i
            public const string SELECT = "netRemote.nav.action.selectPreset"; // Play a preset by its key (confirm on device)
        }

    }

    /// <summary>
    /// Mode keys/ids verified on Roberts 93i (M0 spike, 2026-12-20).
    /// Resolve at runtime from validModes (LIST_GET_NEXT) rather than hardcoding ids.
    /// </summary>
    public static class ModeKeys
    {
        public const string INTERNET_RADIO = "IR";   // key=0 selectable=1
        public const string SPOTIFY = "Spotify";     // key=1 selectable=1
        public const string DMR = "DMR";             // key=2 selectable=0 on 93i (renderer, not a browsable source)
        public const string MUSIC_PLAYER = "MP";      // key=3 selectable=1 (USB/local music AND DLNA/UPnP browse+play on 93i)
        public const string DAB = "DAB";             // key=4 selectable=1
        public const string FM = "FM";               // key=5 selectable=1
        public const string AUX_IN = "AUXIN";         // key=6 selectable=1
    }

    /// <summary>
    /// netRemote.play.control values. These are actions, not state.
    /// The 93i uses 0 to stop Internet Radio, but rejects 0 in Music Player
    /// (USB/DLNA) mode; there, 2 (pause) is the supported way to halt playback.
    /// </summary>
    public static class PlayControl
    {
        public const int STOP = 0;
        public const int PLAY = 1;
        public const int PAUSE = 2;
        public const int NEXT = 3;
        public const int PREVIOUS = 4;

        // Mode-specific Stop actions confirmed on firmware RD93i_V2.10.13c.
        public const int STOP_INTERNET_RADIO = STOP;
        public const int STOP_MUSIC_PLAYER = PAUSE;
    }

    /// <summary>
    /// netRemote.play.status values. The 93i reports 2 while actively playing USB/DLNA files.
    /// Internet Radio reports 6 after Stop; in that state control=1 (Play) does not resume,
    /// but control=0 (Stop) toggles playback back on.
    /// </summary>
    public static class PlayStatusValue
    {
        public const int STOPPED = 0;
        public const int LOADING = 1;
        public const int PLAYING = 2;
        public const int PAUSED = 3;
        public const int IDLE = 6; // observed on 93i Internet Radio after Stop
    }
}

