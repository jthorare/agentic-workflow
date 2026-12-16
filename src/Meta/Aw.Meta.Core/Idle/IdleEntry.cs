namespace Aw.Meta.Core.Idle;

/// <summary>One lane's idle clock.</summary>
/// <param name="Since">When the current idle stretch began; LANE IDLE's minutes count from here.</param>
/// <param name="Mark">When the limit starts counting: the stretch's start, or the last LANE IDLE report.</param>
/// <param name="Activity">The last activity time seen; a later one restarts the clock.</param>
/// <param name="Pending">Whether the previous look already found the lane past its limit (two looks must agree).</param>
/// <param name="Count">How many LANE IDLE reports in a row, with no busy look between them.</param>
/// <param name="Reported">Whether a LANE IDLE (or LANE IDLE?) was printed since the lane was last seen busy, so LANE BUSY is owed when it works again.</param>
/// <param name="Unseen">Whether the clock runs on an unseen remote lane's last message rather than a read state.</param>
internal sealed record IdleEntry(DateTimeOffset Since, DateTimeOffset Mark, DateTimeOffset? Activity, bool Pending, int Count, bool Reported, bool Unseen);
