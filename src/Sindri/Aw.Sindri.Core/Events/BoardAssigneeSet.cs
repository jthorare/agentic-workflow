using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A manual board was set to follow a Linear user's assigned issues; its cards and links stay.</summary>
/// <param name="Board">The board.</param>
/// <param name="Assignee">The user.</param>
public sealed record BoardAssigneeSet(BoardId Board, BoardAssignee Assignee);
