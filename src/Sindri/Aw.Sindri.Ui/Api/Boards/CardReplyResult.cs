namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What became of a send.</summary>
internal sealed record CardReplyResult(string ReplyId = "", string Outcome = "", string? Note = null);
