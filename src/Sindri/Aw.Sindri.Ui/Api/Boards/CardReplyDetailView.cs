namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The reply part, the status line, the seat and the links of GET /sindri/board-cards/{card}.</summary>
internal sealed record CardReplyDetailView(CardReplyVersionView? Card = null, IReadOnlyList<CardReplyRowView>? Replies = null, CardReplyStateView? Reply = null, CardStatusView? Status = null, CardAgentSeatView? Agent = null,
    IReadOnlyList<CardLinkView>? Links = null);
