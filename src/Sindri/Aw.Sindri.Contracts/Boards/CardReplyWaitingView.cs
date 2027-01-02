namespace Aw.Sindri.Contracts.Boards;

/// <summary>CardReplyWaitingView on the HTTP API.</summary>
public sealed record CardReplyWaitingView(string ReplyId = "", string Note = "", string Text = "", string From = "");
