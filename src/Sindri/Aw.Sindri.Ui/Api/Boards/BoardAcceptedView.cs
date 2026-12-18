namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The ledger sequence nested in a board write response (mirrors CommandAccepted without referencing parent namespace Aw.Sindri.Ui.Api).</summary>
/// <param name="Sequence">The ledger sequence for read-your-writes.</param>
internal sealed record BoardAcceptedView(long Sequence);
