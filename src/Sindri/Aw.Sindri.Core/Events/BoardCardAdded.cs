using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was added to a board, at version 1.</summary>
/// <param name="Card">Its id.</param>
/// <param name="Board">The board.</param>
/// <param name="Column">The column.</param>
/// <param name="Title">The title.</param>
/// <param name="IssueKey">The tracker issue, or null.</param>
/// <param name="PrimaryPr">The PR it is bound to ('owner/name#42'), or null.</param>
/// <param name="Source">What the card stands for (issue 5247); null in an event recorded before sources.</param>
public sealed record BoardCardAdded(BoardCardId Card, BoardId Board, string Column, string Title, string? IssueKey, string? PrimaryPr, BoardCardSource? Source = null);
