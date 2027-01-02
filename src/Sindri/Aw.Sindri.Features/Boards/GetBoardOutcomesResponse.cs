using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What every card of a board proved, the finished ones included.</summary>
/// <param name="AsOf">How new the read is.</param>
/// <param name="Board">The board.</param>
/// <param name="ClosePolicy">What the board needs before it may close, or null for no rule.</param>
/// <param name="AutoMergeProven">Whether a workflow may merge a proven card without a question.</param>
/// <param name="ProvenCount">Cards with a passing proof of their newest commit that nobody needs to look at.</param>
/// <param name="UnprovenCount">Cards with no passing proof.</param>
/// <param name="StaleCount">Cards whose proof is of an earlier commit.</param>
/// <param name="SubjectivePendingCount">Cards whose proof passed and that a person must still look at.</param>
/// <param name="Outcomes">A line per card, the newest proof first, then the cards without one.</param>
public sealed record GetBoardOutcomesResponse(
    AsOf AsOf, BoardId Board, BoardClosePolicy? ClosePolicy, bool AutoMergeProven,
    int ProvenCount, int UnprovenCount, int StaleCount, int SubjectivePendingCount,
    IReadOnlyList<BoardCardOutcome> Outcomes)
{
    /// <summary>Cards the owner exempted at the commit they stand at.</summary>
    public int ExemptCount { get; init; }
}
