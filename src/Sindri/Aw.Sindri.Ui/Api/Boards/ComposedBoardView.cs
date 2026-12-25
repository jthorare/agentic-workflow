namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One board as its read composes it (D14).</summary>
/// <param name="Board">The board.</param>
/// <param name="Cards">Its stored cards, each with its PR's live state when it is bound to an open PR.</param>
/// <param name="PrOnly">The open PRs no card is bound to, as PR-only cards.</param>
/// <param name="LeftBehind">"PRs left behind (N)", as served.</param>
/// <param name="Github">The GitHub source's state; null when no GitHub source is configured.</param>
/// <param name="SessionOnly">Live agent sessions working on the repo not linked to a card or open PR; null or empty when none.</param>
/// <param name="Removed">The cards removed from this board, each restorable; null or empty when none.</param>
/// <param name="Saved">The saved board's cards, when served.</param>
/// <param name="PullsRead">True when a linked pull request of the board's repo that has no state here is no longer open.</param>
/// <param name="ReadPulls">The board's repo (owner/name) while GitHub is connected and Sindri doesn't read its pull requests; null otherwise.</param>
internal sealed record ComposedBoardView(
    BoardRowView Board,
    IReadOnlyList<BoardCardView>? Cards,
    IReadOnlyList<BoardPrOnlyCardView>? PrOnly,
    int LeftBehind,
    BoardSourceView? Github = null,
    IReadOnlyList<BoardSessionOnlyCardView>? SessionOnly = null,
    IReadOnlyList<BoardCardRowView>? Saved = null,
    IReadOnlyList<BoardCardRowView>? Removed = null,
    string? ReadPulls = null,
    bool PullsRead = false);
