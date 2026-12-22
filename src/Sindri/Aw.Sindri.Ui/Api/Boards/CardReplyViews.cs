namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The reply part of GET /sindri/board-cards/{card}.</summary>
internal sealed record CardReplyDetailView(CardReplyVersionView? Card = null, IReadOnlyList<CardReplyRowView>? Replies = null, CardReplyStateView? Reply = null);

/// <summary>The card version a send must name.</summary>
internal sealed record CardReplyVersionView(long Version = 0);

/// <summary>One delivered reply.</summary>
internal sealed record CardReplyRowView(string Caller = "", string Text = "", DateTimeOffset At = default);

/// <summary>Where the next reply goes.</summary>
internal sealed record CardReplyStateView(string Availability = "unavailable", string? Route = null, string? Target = null, string? Reason = null, string? PendingReplyId = null, string? Question = null);

/// <summary>POST /sindri/boards/cards/{card}/reply.</summary>
internal sealed record CardReplyBody(string ReplyId, string Text, long ExpectedVersion, string ExpectedTarget);

/// <summary>POST /sindri/boards/cards/{card}/reply/release.</summary>
internal sealed record CardReplyReleaseBody(string ReplyId);

/// <summary>What became of a send.</summary>
internal sealed record CardReplyResult(string ReplyId = "", string Outcome = "");
