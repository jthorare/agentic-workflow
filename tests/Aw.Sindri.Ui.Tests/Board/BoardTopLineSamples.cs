using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Boards with cards that wait, for the board's top line.</summary>
internal static class BoardTopLineSamples
{
    internal static BoardCardView Waiting(string id, string title, int minutesAgo) =>
        BoardSamples.Card(id, "In Progress", title) with
        {
            Status = new CardStatusView("Waiting", "waiting", "Waiting · step 2 of 6", BoardSamples.Noon.AddMinutes(-minutesAgo)),
        };

    internal static BoardCardView Asking(string id, string title, int minutesAgo, string question) =>
        Waiting(id, title, minutesAgo) with
        {
            LatestRun = new BoardCardRunSummaryView("build@1:" + id, "build", "waiting", Error: null, BoardSamples.Noon, EndedAt: null, WaitingQuestion: question),
        };

    /// <summary>A stored card with no run whose live session asks, as the server says it.</summary>
    internal static BoardCardView SessionAsks(string id, string title, int minutesAgo) =>
        Waiting(id, title, minutesAgo) with
        {
            Status = new CardStatusView("Needs you", "waiting", "Needs you", BoardSamples.Noon.AddMinutes(-minutesAgo), NeedsYou: true),
        };

    internal static BoardCardView Failed(string id, string title, int minutesAgo) =>
        Waiting(id, title, minutesAgo) with
        {
            Status = new CardStatusView("Failed", "failed", "Failed", BoardSamples.Noon.AddMinutes(-minutesAgo)),
        };

    internal static BoardCardView Quiet(string id, string title) =>
        BoardSamples.Card(id, "In Progress", title) with { Status = new CardStatusView("Idle", "quiet", "Idle", Since: null) };

    internal static ComposedBoardView Board(params BoardCardView[] cards) => BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github);

    /// <summary>Three cards wait; "Round fees" has waited longest.</summary>
    internal static ComposedBoardView Three { get; } = Board(
        Waiting("crd_a", "Export totals", 30),
        Waiting("crd_b", "Round fees", 60),
        Waiting("crd_c", "Name the setting", 5),
        Quiet("crd_d", "Old notes"));
}
