using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Pauses, resumes or disables a board column-to-workflow binding (issue 5248).</summary>
internal sealed record SetBoardBindingStateRequest(string Board, string BindingId, bool Paused, bool Disabled) : ICommand<BoardBindingResponse>;
