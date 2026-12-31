namespace Aw.Sindri.Contracts.Boards;

/// <summary>The answer of a board card write (add, move, hands-off).</summary>
/// <param name="Card">The updated card row, when returned.</param>
/// <param name="Changed">False when the server found the card as asked and wrote nothing.</param>
public sealed record BoardCardChangedResult(BoardCardRowView? Card = null, bool Changed = true);
