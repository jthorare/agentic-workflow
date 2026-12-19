using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.binding.settled' (issue 5567): the one decision about the card of a run that a board binding started, recorded once per run.</summary>
/// <param name="Run">The run that ended.</param>
/// <param name="Binding">The binding that started it.</param>
/// <param name="Card">The card it ran for.</param>
/// <param name="Moved">Whether the card was moved to the binding's outcome column.</param>
/// <param name="Reason">Why: 'moved', or the reason the card was left where it is ('card-changed', 'hands-off', 'binding-changed', 'auto-move-off', 'run-not-succeeded' and the like).</param>
/// <param name="Column">The column the card was moved to; null when it was not moved.</param>
public sealed record BoardBindingSettled(WorkflowRunId Run, BoardBindingId Binding, BoardCardId Card, bool Moved, string Reason, string? Column = null);
