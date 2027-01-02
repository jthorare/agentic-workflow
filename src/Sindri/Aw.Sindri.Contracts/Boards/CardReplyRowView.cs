namespace Aw.Sindri.Contracts.Boards;

/// <summary>One delivered reply.</summary>
public sealed record CardReplyRowView(string Caller = "", string Text = "", DateTimeOffset At = default, string ReplyId = "");
