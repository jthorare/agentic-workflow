namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One delivered reply.</summary>
internal sealed record CardReplyRowView(string Caller = "", string Text = "", DateTimeOffset At = default, string ReplyId = "");
