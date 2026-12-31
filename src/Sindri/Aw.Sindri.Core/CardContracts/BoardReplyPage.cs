namespace Aw.Sindri.Core.CardContracts;

/// <summary>One page of replies, newest first.</summary>
/// <param name="Rows">The replies.</param>
/// <param name="Next">The cursor of the next page, or null.</param>
public sealed record BoardReplyPage(IReadOnlyList<BoardCardReplyRow> Rows, long? Next);
