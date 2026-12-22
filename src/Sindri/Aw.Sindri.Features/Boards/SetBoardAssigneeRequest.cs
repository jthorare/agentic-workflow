using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sets a manual board to follow the connected Linear user's open assigned issues (POST /sindri/boards/{board}/assignee).</summary>
/// <param name="Board">The board id.</param>
public sealed record SetBoardAssigneeRequest(string Board) : ICommand<SyncBoardLinearResponse>;
