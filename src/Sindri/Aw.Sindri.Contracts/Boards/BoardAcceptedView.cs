namespace Aw.Sindri.Contracts.Boards;

/// <summary>The ledger sequence nested in a board write response (mirrors CommandAccepted without referencing parent namespace Aw.Sindri.Contracts).</summary>
/// <param name="Sequence">The ledger sequence for read-your-writes.</param>
public sealed record BoardAcceptedView(long Sequence);
