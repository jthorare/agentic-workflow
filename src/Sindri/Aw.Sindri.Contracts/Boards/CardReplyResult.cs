namespace Aw.Sindri.Contracts.Boards;

/// <summary>What became of a send.</summary>
public sealed record CardReplyResult(string ReplyId = "", string Outcome = "", string? Note = null);
