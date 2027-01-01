namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>The four kinds of notification that Sindri sends. The names are Sindri's own; see ApplePushRequest.</summary>
internal static class NoticeCategories
{
    internal const string NeedsYou = "SINDRI_NEEDS_YOU";
    internal const string HighRisk = "SINDRI_NEEDS_YOU_HIGH_RISK";
    internal const string PrReady = "SINDRI_PR_READY";
    internal const string MateUpdate = "SINDRI_MATE_UPDATE";

    internal const string ReplyAgent = "REPLY_AGENT";
    internal const string ReplyMate = "REPLY_MATE";

    /// <summary>Gets what iOS may offer with these settings. A risky question has no reply, and the Mate has one only when the lock allows it.</summary>
    /// <param name="data">The phone's settings.</param>
    /// <returns>The categories.</returns>
    internal static IReadOnlyList<NoticeCategory> For(PhoneData data) =>
    [
        new(NeedsYou, [new(ReplyAgent, "Reply", TakesText: true), new("OPEN_NEEDS_YOU", "Open Needs You", TakesText: false)]),
        new(HighRisk, [new("OPEN_NEEDS_YOU", "Open Needs You", TakesText: false)]),
        new(PrReady, [new("OPEN_REVIEW", "Open review", TakesText: false)]),
        new(MateUpdate, data.LockOn && !data.MateReplies
            ? [new("OPEN_MATE", "Open Mate", TakesText: false)]
            : [new(ReplyMate, "Reply to Mate", TakesText: true), new("OPEN_MATE", "Open Mate", TakesText: false)]),
    ];
}
