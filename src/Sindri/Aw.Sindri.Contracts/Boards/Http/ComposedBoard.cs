using Aw.Sindri.Contracts.Projects.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A board as its read composes it (D14): the stored cards with their PR's live state, the open PRs no card is bound to as PR-only cards, the live sessions working on the repo as session-only cards, and the radar count.</summary>
/// <param name="Board">The board.</param>
/// <param name="Cards">Its stored cards, each with its PR's live state when it is bound to an open PR.</param>
/// <param name="PrOnly">The open PRs no card on any board is bound to, as PR-only cards (never stored; not draggable).</param>
/// <param name="LeftBehind">"PRs left behind (N)": the PRs shown here with a radar bucket, hands-off cards and drafts left out.</param>
/// <param name="Github">The GitHub source's state, or null when no GitHub source is configured (the board then shows "Connect GitHub for PR Radar").</param>
public sealed record ComposedBoard(BoardRow Board, IReadOnlyList<BoardCardView> Cards, IReadOnlyList<BoardPrOnlyCard> PrOnly, int LeftBehind, ProjectSourceFreshness? Github)
{
    public IReadOnlyList<BoardCardRow>? Saved { get; init; }
    public IReadOnlyList<BoardCardRow>? Removed { get; init; }
    public string? ReadPulls { get; init; }
    public string? PullsSkipped { get; init; }
    public IReadOnlyList<BoardCardRow>? Finished { get; init; }
    public int FinishedCount { get; init; }
    public IReadOnlyList<BoardSessionOnlyCard>? SessionOnly { get; init; }
    public BoardMergeRule? Merge { get; init; }
    public BoardSetup? Setup { get; init; }
}
