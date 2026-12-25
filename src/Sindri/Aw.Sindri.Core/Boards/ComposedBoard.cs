using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Boards;

/// <summary>A board as its read composes it (D14): the stored cards with their PR's live state, the open PRs no card is bound to as PR-only cards, the live sessions working on the repo as session-only cards, and the radar count.</summary>
/// <param name="Board">The board.</param>
/// <param name="Cards">Its stored cards, each with its PR's live state when it is bound to an open PR.</param>
/// <param name="PrOnly">The open PRs no card on any board is bound to, as PR-only cards (never stored; not draggable).</param>
/// <param name="LeftBehind">"PRs left behind (N)": the PRs shown here with a radar bucket, hands-off cards and drafts left out.</param>
/// <param name="Github">The GitHub source's state, or null when no GitHub source is configured (the board then shows "Connect GitHub for PR Radar").</param>
public sealed record ComposedBoard(BoardRow Board, IReadOnlyList<BoardCardView> Cards, IReadOnlyList<BoardPrOnlyCard> PrOnly, int LeftBehind, ProjectSourceFreshness? Github)
{
    /// <summary>An assigned-to-me board's kept cards that aren't current assignments (read only); left out when there are none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardCardRow>? Saved { get; init; }

    /// <summary>The cards the owner took off this board, newest change first, each restorable; left out when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardCardRow>? Removed { get; init; }

    /// <summary>The board's repo ("owner/name") while GitHub is connected and Sindri doesn't read its pull requests: the board offers to read them (POST /sindri/reviews/repos). Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReadPulls { get; init; }

    /// <summary>The cards cleanup took off this board once their work was finished, newest first, each reopenable; left out when empty. A read sends the first ones only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardCardRow>? Finished { get; init; }

    /// <summary>How many finished cards the board has; left out when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FinishedCount { get; init; }

    /// <summary>Live agent sessions working on this board's repo that are not linked to any stored card or open PR (never stored; not draggable); left out when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardSessionOnlyCard>? SessionOnly { get; init; }

    /// <summary>The board's merge permission (seam B); null, and left out, until W11 stores it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardMergeRule? Merge { get; init; }

    /// <summary>The shared board it was set up from (seam C); null, and left out, until W3 stores it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardSetup? Setup { get; init; }

    /// <summary>Cards already on this board grouped under their stable Linear project key (issue 5253); left out when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardProjectGrouping? ProjectGroups { get; init; }

    /// <summary>The finished cards whose pull request a stored record says merged, for the project counts; never served.</summary>
    [JsonIgnore]
    public IReadOnlySet<BoardCardId>? FinishedMerged { get; init; }
}
