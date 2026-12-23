namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The reply part of GET /sindri/board-cards/{card}.</summary>
internal sealed record CardReplyDetailView(CardReplyVersionView? Card = null, IReadOnlyList<CardReplyRowView>? Replies = null, CardReplyStateView? Reply = null);
