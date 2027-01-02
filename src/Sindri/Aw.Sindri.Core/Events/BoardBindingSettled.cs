using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>
/// Payload of 'board.binding.settled' (issue 5567): the one decision Auto-move took about a card, recorded once per run that a binding started, or once per
/// card version when an automated move entered a column the card already went through in the same chain and so started no workflow.
/// </summary>
/// <param name="Card">The card.</param>
/// <param name="Moved">Whether the card was moved to the binding's outcome column.</param>
/// <param name="Reason">'moved', or why the card was left where it is (<see cref="CardContracts.BoardAutoMoveReasons"/>).</param>
/// <param name="Column">The column the card moved to, would have moved to, or entered; null when there is none.</param>
/// <param name="Run">The run that succeeded; null when an automated move was looked at.</param>
/// <param name="Binding">The binding that started the run; null with no run.</param>
public sealed record BoardBindingSettled(
    BoardCardId Card,
    bool Moved,
    string Reason,
    string? Column = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkflowRunId? Run = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardBindingId? Binding = null)
{
    /// <summary>What the reason's words name: why a column's skill was not sent, the commit of the base branch that fails the same checks, or how often the card went through a column that lets it in more than once.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Detail { get; init; }
}
