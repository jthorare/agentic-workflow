using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The pure decision of issue 5567: whether the card of a run that a board binding started moves to the binding's outcome column now that the run succeeded.</summary>
internal static class BoardRunOutcomeRules
{
    /// <summary>The idempotency key of the recorded decision for a run.</summary>
    /// <param name="run">The run id.</param>
    /// <returns>The key.</returns>
    internal static string Key(WorkflowRunId run) => $"board.binding.settled:{run.Value}";

    /// <summary>Decides whether the card moves. What a person did to the card, its board or the binding since the run started wins.</summary>
    /// <param name="trigger">What the binding wrote at the start.</param>
    /// <param name="facts">The board, binding and card now, and what touched the card since the start.</param>
    /// <returns><see cref="BoardAutoMoveReasons.Moved"/> when the card moves to the binding's outcome column, else the reason it stays.</returns>
    internal static string Decide(BoardRunTrigger trigger, BoardRunFacts facts)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(facts);
        return facts switch
        {
            { Card.Archived: true } => BoardAutoMoveReasons.CardGone,
            { Board: null or { AutoMove: false } } => BoardAutoMoveReasons.AutoMoveOff,
            { Touched: { } touched } => touched,
            { Binding: null } => BoardAutoMoveReasons.BindingChanged,
            { Binding: { } binding } when binding.Revision != trigger.BindingRevision || binding.OutcomeDestination is not { Length: > 0 } => BoardAutoMoveReasons.BindingChanged,
            { Binding.OutcomeDestination: { } destination } when string.Equals(destination, facts.Card.Column, StringComparison.OrdinalIgnoreCase) => BoardAutoMoveReasons.AlreadyThere,
            { Binding.OutcomeDestination: { } destination } when BoardAutoChain.Stops(facts.History, destination, entered: false) => BoardAutoMoveReasons.ChainStopped,
            _ => BoardAutoMoveReasons.Moved,
        };
    }
}
