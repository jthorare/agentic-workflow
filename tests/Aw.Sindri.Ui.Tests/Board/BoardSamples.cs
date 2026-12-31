using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Boards as GET /sindri/boards/{board} composes them, for the board's tests.</summary>
internal static class BoardSamples
{
    private static readonly System.Globalization.CultureInfo _invariant = System.Globalization.CultureInfo.InvariantCulture;

    internal static readonly DateTimeOffset Noon = DateTimeOffset.Parse("2026-12-16T12:00:00Z", _invariant);

    internal static BoardRowView Row { get; } = new("brd_1", "Engineering", ["Backlog", "In Progress", "In Review", "Done"], "acme/app");

    internal static BoardSourceView Github { get; } = new("github", Usable: true, Noon);

    internal static BoardPrStatusView Pr(int number, string title = "Fix the login timeout", string? radar = null, string review = "none", string? ci = "pass", bool? conflict = false, bool draft = false, string? url = "")
        => new(string.Create(_invariant, $"acme/app#{number}"), title, "sam", url is { Length: 0 } ? string.Create(_invariant, $"https://github.com/acme/app/pull/{number}") : url, draft, review, ci, conflict, Noon, radar);

    internal static BoardPrOnlyCardView PrOnly(BoardPrStatusView pr, params string[] rexBlocks) =>
        new(pr, pr.Draft ? "Drafts" : "In Review", [], rexBlocks.Length > 0 ? ["ses_1"] : [], rexBlocks.Length > 0 ? rexBlocks : null);

    internal static BoardCardView Card(string id, string column, string title, BoardPrStatusView? pr = null, bool handsOff = false, int sessions = 0, IReadOnlyList<string>? rexBlocks = null, string? issue = null, int? working = null, bool ofIssue = false) =>
        new(new BoardCardRowView(id, column, title, issue, pr?.Pr, handsOff), pr, [], [.. Enumerable.Range(0, sessions).Select(static i => string.Create(_invariant, $"ses_{i}"))], rexBlocks, WorkingSessions: working ?? sessions, OfIssue: ofIssue);

    internal static ComposedBoardView Board(IReadOnlyList<BoardCardView> cards, IReadOnlyList<BoardPrOnlyCardView> prOnly, int leftBehind, BoardSourceView? github) =>
        new(Row, cards, prOnly, leftBehind, github);

    /// <summary>
    /// The typical board: two stored cards (one in progress with a session, one hands-off with a failing PR) and five PR-only cards, one per radar bucket, plus a quiet PR and a draft.
    /// Five PRs are left behind: the hands-off card's failing PR is not counted.
    /// </summary>
    internal static ComposedBoardView Typical { get; } = Board(
        [
            Card("crd_1", "In Progress", "Rate limit the export", Pr(40, "Rate limit the export", ci: "running"), sessions: 1),
            Card("crd_2", "Backlog", "Old spike", Pr(41, "Old spike", radar: "ci_failing_idle", ci: "fail"), handsOff: true),
        ],
        [
            PrOnly(Pr(42, radar: "ready_merge", review: "approved"), "blk_42"),
            PrOnly(Pr(43, "Add the audit log", radar: "review_waiting", review: "waiting")),
            PrOnly(Pr(44, "Bump the SDK", radar: "ci_failing_idle", ci: "fail")),
            PrOnly(Pr(45, "Move the settings page", radar: "conflicts_idle", conflict: true)),
            PrOnly(Pr(46, "Tidy the README", radar: "stale_idle", ci: null)),
            PrOnly(Pr(47, "Fresh work", ci: "running")),
            PrOnly(Pr(48, "Parked idea", draft: true)),
        ],
        leftBehind: 5,
        Github);
}
