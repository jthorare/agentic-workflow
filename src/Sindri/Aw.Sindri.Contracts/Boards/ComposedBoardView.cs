namespace Aw.Sindri.Contracts.Boards;

/// <summary>One board as its read composes it (D14).</summary>
/// <param name="Board">The board.</param>
/// <param name="Cards">Its stored cards, each with its PR's live state when it is bound to an open PR.</param>
/// <param name="PrOnly">The open PRs no card is bound to, as PR-only cards.</param>
/// <param name="LeftBehind">"PRs left behind (N)", as served.</param>
/// <param name="Github">The GitHub source's state; null when no GitHub source is configured.</param>
/// <param name="SessionOnly">Live agent sessions working on the repo not linked to a card or open PR; null or empty when none.</param>
/// <param name="Removed">The cards removed from this board, each restorable; null or empty when none.</param>
/// <param name="Finished">The newest of the cards cleanup archived once their work was finished; null or empty when none.</param>
/// <param name="FinishedCount">How many finished cards the board has.</param>
/// <param name="Saved">The saved board's cards, when served.</param>
/// <param name="ReadPulls">The board's repo (owner/name) while GitHub is connected and Sindri doesn't read its pull requests; null otherwise.</param>
/// <param name="PullsSkipped">One line while Sindri does not look for pull requests from the branches of the board's repo: the repo, the host and what to change; null otherwise.</param>
public sealed record ComposedBoardView(
    BoardRowView Board,
    IReadOnlyList<BoardCardView>? Cards,
    IReadOnlyList<BoardPrOnlyCardView>? PrOnly,
    int LeftBehind,
    BoardSourceView? Github = null,
    IReadOnlyList<BoardSessionOnlyCardView>? SessionOnly = null,
    IReadOnlyList<BoardCardRowView>? Saved = null,
    IReadOnlyList<BoardCardRowView>? Removed = null,
    string? ReadPulls = null,
    IReadOnlyList<BoardCardRowView>? Finished = null,
    int FinishedCount = 0,
    string? PullsSkipped = null);
