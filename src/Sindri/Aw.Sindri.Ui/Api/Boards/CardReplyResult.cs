namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What became of a send. A reply that waits has a sentence for the person in Note.</summary>
internal sealed record CardReplyResult(string ReplyId = "", string Outcome = "", string? Note = null);
