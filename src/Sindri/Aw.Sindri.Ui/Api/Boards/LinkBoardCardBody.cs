namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/board-cards/link: links a card to a reference of a kind ('evidence' for an issue URL).</summary>
internal sealed record LinkBoardCardBody(string Card, string Kind, string Reference);
