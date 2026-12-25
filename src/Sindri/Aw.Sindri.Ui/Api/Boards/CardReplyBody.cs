namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/cards/{card}/reply.</summary>
internal sealed record CardReplyBody(string ReplyId, string Text, long ExpectedVersion, string ExpectedTarget, IReadOnlyList<string>? Accepts = null);
