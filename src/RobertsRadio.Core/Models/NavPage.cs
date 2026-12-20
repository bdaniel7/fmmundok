namespace RobertsRadio.Core.Models;

/// <summary>
/// One page of an FSAPI navigation list, including the radio-reported status so the UI can
/// distinguish "empty" from "blocked"/"error" instead of silently showing an empty list.
/// </summary>
public sealed record NavPage(
    IReadOnlyList<NavItem> Items,
    string Status,
    string Error,
    int NumItems,
    bool IsEnd)
{
    public bool IsReady => Status is "FS_OK" or "FS_LIST_END";
    public bool IsBlocked => Status == "FS_NODE_BLOCKED";
    public bool IsFailed => Status == "FS_FAIL";
    public bool CanLoadMore => !IsEnd && (NumItems < 0 || Items.Count < NumItems);
}
