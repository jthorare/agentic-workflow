using System.Text.Json.Serialization;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>One card with everything it ever had.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Card">The card: its source (the identity its id comes from), primary PR, open link conflicts and last reopen.</param>
/// <param name="Links">Every PR, run, session, branch and piece of evidence it holds, oldest first, with which PR is primary now.</param>
/// <param name="History">Every change, oldest first.</param>
public sealed record GetBoardCardResponse(AsOf AsOf, BoardCardRow Card, IReadOnlyList<BoardCardLinkView> Links, IReadOnlyList<BoardCardHistoryRow> History)
{
    /// <summary>Delivered replies, newest first.</summary>
    public IReadOnlyList<BoardCardReplyRow> Replies { get; init; } = [];

    /// <summary>The cursor for older replies, or null.</summary>
    public long? NextBeforeSeq { get; init; }

    /// <summary>Where a new reply would go.</summary>
    public CardReplyState? Reply { get; init; }

    /// <summary>The card's seat, as GET /sindri/boards/cards/{card}/agent answers it; null, and left out, when it could not be read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardAgentSeat? Agent { get; init; }

    /// <summary>The card's status line (seam A), the same as on the board; null, and left out, when none was made.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStatus? Status { get; init; }

    /// <summary>The card's own merge permission (seam B); null, and left out, until W11 stores it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardMergeRule? Merge { get; init; }

    /// <summary>The guidance of the card's column, a person's words for its agent; left out when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Guidance { get; init; }

    /// <summary>The workflows the card's column offers its agent; left out when the column has no rule or it could not be read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ColumnWorkflow>? Workflows { get; init; }
}
