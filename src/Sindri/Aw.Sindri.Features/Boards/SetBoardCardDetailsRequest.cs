using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Saves a card's own fields (POST /sindri/board-cards/details, 'sindri board card details'; issue 5808). Null leaves a field as it is; an empty text clears it.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Notes">The notes, or null.</param>
/// <param name="Priority">The priority word, or null.</param>
/// <param name="Due">The due date, or null.</param>
/// <param name="Labels">The labels, or null.</param>
/// <param name="Agent">The agent a plain Start of the card takes (issue 7014), one the card's own list offers now, or null.</param>
/// <param name="Title">The new title (issue 6102), one line, or null; refused for a card from Linear.</param>
public sealed record SetBoardCardDetailsRequest(string Card, string? Notes = null, string? Priority = null, string? Due = null, string? Labels = null, string? Agent = null, string? Title = null) : ICommand<BoardCardResponse>;
