namespace RobertsRadio.Core.FsApi;

public static class FsApiStatus
{
    public const string OK = "FS_OK";
    public const string FAIL = "FS_FAIL";
    public const string PACKET_BAD = "FS_PACKET_BAD";
    public const string NODE_BLOCKED = "FS_NODE_BLOCKED";
    public const string NODE_DOES_NOT_EXIST = "FS_NODE_DOES_NOT_EXIST";
    public const string LIST_END = "FS_LIST_END";

    // Some firmware versions report session problems with these codes; detection in FsApiClient
    // also accepts any status containing "SESSION" or "SID" so newer codes are handled.
    public const string INVALID_SESSION = "FS_INVALID_SESSION";
    public const string SESSION_EXPIRED = "FS_SESSION_EXPIRED";
}
