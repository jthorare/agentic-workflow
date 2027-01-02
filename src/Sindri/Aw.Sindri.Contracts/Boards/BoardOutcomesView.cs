namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/boards/{board}/outcomes: what every card of a board proved, the finished ones included.</summary>
/// <param name="Board">The board.</param>
/// <param name="ClosePolicy">What the board needs before it may close, or null for no rule.</param>
/// <param name="AutoMergeProven">Whether a workflow may merge a proven card without a question.</param>
/// <param name="ProvenCount">Cards with a passing proof of their newest commit.</param>
/// <param name="Outcomes">A line per card, the newest proof first.</param>
public sealed record BoardOutcomesView(
    string Board, BoardClosePolicyView? ClosePolicy = null, bool AutoMergeProven = false, int ProvenCount = 0,
    IReadOnlyList<BoardCardOutcomeView>? Outcomes = null);
