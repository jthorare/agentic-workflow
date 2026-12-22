using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Request to put the windows a board's Rex Wall moved back into the sessions they came from (issue 5537).</summary>
/// <param name="Board">The board whose Wall moves to undo.</param>
public sealed record RestoreRexWallRequest(string Board) : ICommand<RestoreRexWallResponse>;
