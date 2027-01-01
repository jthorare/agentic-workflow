namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>Credential-free summary for one paired Mac or the aggregate 'All Computers (Urgent)' view.</summary>
/// <param name="ComputerId">The saved computer id, or <see cref="WidgetSnapshot.AllComputersId"/>.</param>
/// <param name="ComputerName">The scrubbed display name.</param>
/// <param name="NeedsYouCount">Total items waiting on the owner.</param>
/// <param name="ReviewsWaitingCount">Total PRs waiting for the owner's review.</param>
/// <param name="ActiveBoardsCount">Total active boards on this computer.</param>
/// <param name="NeedsYou">Up to 5 scrubbed Needs You rows.</param>
/// <param name="Reviews">Up to 5 scrubbed review rows.</param>
/// <param name="Boards">Up to 5 scrubbed board or card rows.</param>
/// <param name="IsOnline">True when the computer was reachable at snapshot time.</param>
/// <param name="AsOf">When these rows were read, or null for the snapshot's own time. One computer can be older than the others.</param>
public sealed record WidgetComputerSummary(
    string ComputerId,
    string ComputerName,
    int NeedsYouCount,
    int ReviewsWaitingCount,
    int ActiveBoardsCount,
    IReadOnlyList<WidgetItemSummary> NeedsYou,
    IReadOnlyList<WidgetItemSummary> Reviews,
    IReadOnlyList<WidgetItemSummary> Boards,
    bool IsOnline = true,
    DateTimeOffset? AsOf = null);
