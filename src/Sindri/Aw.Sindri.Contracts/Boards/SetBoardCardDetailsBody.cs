namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/board-cards/details. A field left null stays as it is; an empty one is cleared.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Notes">The notes.</param>
/// <param name="Priority">The priority word.</param>
/// <param name="Due">The due date as typed.</param>
/// <param name="Labels">The labels as typed.</param>
/// <param name="Agent">The agent a plain Start of the card takes.</param>
public sealed record SetBoardCardDetailsBody(string Card, string? Notes, string? Priority, string? Due, string? Labels, string? Agent = null);
