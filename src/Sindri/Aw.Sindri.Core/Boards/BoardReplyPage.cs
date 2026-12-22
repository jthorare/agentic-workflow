namespace Aw.Sindri.Core.Boards;

/// <summary>One page of a card's replies, newest first.</summary>
/// <param name="Rows">The replies.</param>
/// <param name="Next">The cursor of the next page, or null.</param>
public sealed record BoardReplyPage(IReadOnlyList<BoardCardReplyRow> Rows, long? Next);
