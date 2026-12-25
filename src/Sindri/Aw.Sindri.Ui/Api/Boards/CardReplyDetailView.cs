namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The reply part, the status line and the seat of GET /sindri/board-cards/{card}.</summary>
internal sealed record CardReplyDetailView(CardReplyVersionView? Card = null, IReadOnlyList<CardReplyRowView>? Replies = null, CardReplyStateView? Reply = null, CardStatusView? Status = null, CardAgentSeatView? Agent = null);
