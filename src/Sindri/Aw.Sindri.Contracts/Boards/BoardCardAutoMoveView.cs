namespace Aw.Sindri.Contracts.Boards;

/// <summary>Why Auto-move left a card where it is (issue 5567).</summary>
/// <param name="Reason">The reason's code ('moved-by-person', 'chain-stopped' and the like).</param>
/// <param name="Text">The reason as one sentence.</param>
public sealed record BoardCardAutoMoveView(string Reason, string Text);
