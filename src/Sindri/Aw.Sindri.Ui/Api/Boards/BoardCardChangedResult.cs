namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The answer of a board card write (add, move, hands-off).</summary>
/// <param name="Card">The updated card row, when returned.</param>
internal sealed record BoardCardChangedResult(BoardCardRowView? Card = null);
