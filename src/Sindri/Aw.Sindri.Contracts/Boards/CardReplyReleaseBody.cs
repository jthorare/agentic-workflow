namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/cards/{card}/reply/release.</summary>
public sealed record CardReplyReleaseBody(string ReplyId);
