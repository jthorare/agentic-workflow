namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A reply that Sindri took and has not given to the agent yet.</summary>
internal sealed record CardReplyWaitingView(string ReplyId = "", string Note = "");
