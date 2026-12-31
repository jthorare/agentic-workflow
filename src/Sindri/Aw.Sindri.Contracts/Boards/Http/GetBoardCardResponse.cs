using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One card with everything it ever had.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Card">The card: its source (the identity its id comes from), primary PR, open link conflicts and last reopen.</param>
/// <param name="Links">Every PR, run, session, branch and piece of evidence it holds, oldest first, with which PR is primary now.</param>
/// <param name="History">Every change, oldest first.</param>
public sealed record GetBoardCardResponse(AsOf AsOf, BoardCardRow Card, IReadOnlyList<BoardCardLinkView> Links, IReadOnlyList<BoardCardHistoryRow> History)
{
    public IReadOnlyList<BoardCardReplyRow> Replies { get; init; } = [];
    public long? NextBeforeSeq { get; init; }
    public CardReplyState? Reply { get; init; }
    public CardAgentSeat? Agent { get; init; }
    public CardStatus? Status { get; init; }
    public CardMergeRule? Merge { get; init; }
    public string? Guidance { get; init; }
    public IReadOnlyList<ColumnWorkflow>? Workflows { get; init; }
}
