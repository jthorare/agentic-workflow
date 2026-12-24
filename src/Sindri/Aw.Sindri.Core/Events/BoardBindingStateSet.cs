using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.binding.state.set' (issue 5248): pauses, resumes or disables a board column-to-workflow binding.</summary>
/// <param name="Id">The typed binding id.</param>
/// <param name="Board">The board id.</param>
/// <param name="Paused">Whether dispatch is paused.</param>
/// <param name="Disabled">Whether the binding is disabled (preserving existing cards, decisions and history).</param>
/// <param name="Revision">Monotonic binding revision.</param>
public sealed record BoardBindingStateSet(BoardBindingId Id, BoardId Board, bool Paused, bool Disabled, long Revision);
