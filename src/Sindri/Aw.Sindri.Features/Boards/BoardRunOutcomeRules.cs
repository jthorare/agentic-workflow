using Aw.Kernel.Events;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The pure decision of issue 5567: whether the card of a run that a board binding started moves to the binding's outcome column now that the run succeeded.</summary>
internal static class BoardRunOutcomeRules
{
    /// <summary>The idempotency key of the recorded decision for a run.</summary>
    /// <param name="run">The run id.</param>
    /// <returns>The key.</returns>
    internal static string Key(WorkflowRunId run) => $"board.binding.settled:{run.Value}";

    /// <summary>The idempotency key of the recorded stop of a chain: one per version of the card.</summary>
    /// <param name="card">The card as it entered the column.</param>
    /// <returns>The key.</returns>
    internal static string Key(BoardCardRow card) => Key(card.Id, card.Version);

    /// <summary>The same key from a card's id and version.</summary>
    /// <param name="card">The card.</param>
    /// <param name="version">Its version.</param>
    /// <returns>The key.</returns>
    internal static string Key(BoardCardId card, long version) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"board.binding.settled:{card.Value}:v{version}");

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
            { Binding.OutcomeDestination: { } destination } when string.Equals(destination, facts.Card.Column, StringComparison.OrdinalIgnoreCase) => BoardAutoMoveReasons.AlreadyThere,
            { Touched: { } touched } => touched,
            { Binding: null } => BoardAutoMoveReasons.BindingChanged,
            { Binding: { Skills: not null, OutcomeDestination: null or "" } binding }
                when binding.Revision == trigger.BindingRevision => BoardAutoMoveReasons.OutcomeStays,
            { Binding: { } binding } when binding.Revision != trigger.BindingRevision || binding.OutcomeDestination is not { Length: > 0 } => BoardAutoMoveReasons.BindingChanged,
            { Binding.OutcomeDestination: { } destination } when BoardAutoChain.Stops(facts.History, destination, entered: false, facts.MaxEntries) => BoardAutoMoveReasons.ChainStopped,
            _ => BoardAutoMoveReasons.Moved,
        };
    }

    /// <summary>Decides whether the column's skills follow a run that asked for them. Auto-move has no say: a column's skill goes out whatever it is.</summary>
    /// <param name="trigger">What the rule wrote at the start.</param>
    /// <param name="facts">The board, rule and card now, and what touched the card since the start.</param>
    /// <returns><see cref="BoardAutoMoveReasons.NeedsSkill"/> when the first skill goes out, else the reason it doesn't.</returns>
    internal static string DecideSkills(BoardRunTrigger trigger, BoardRunFacts facts)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(facts);
        return facts switch
        {
            { Card.Archived: true } or { Board: null } => BoardAutoMoveReasons.CardGone,
            { Touched: { } touched } => touched,
            { Binding: null or { Paused: true } or { Disabled: true } } => BoardAutoMoveReasons.BindingChanged,
            { Binding: { } binding } when binding.Revision != trigger.BindingRevision => BoardAutoMoveReasons.BindingChanged,
            { Binding: { } binding }
                when !string.Equals(binding.Column, facts.Card.Column, StringComparison.OrdinalIgnoreCase) => BoardAutoMoveReasons.MovedMeanwhile,
            { Binding.Skills: [_, ..] } => BoardAutoMoveReasons.NeedsSkill,
            _ => BoardAutoMoveReasons.OutcomeStays,
        };
    }

    /// <summary>What a stopped chain's words say about the count: nothing for a column that lets a card in once.</summary>
    /// <param name="maxEntries">How many times the card may enter the column on its own.</param>
    /// <returns>The number, or null for one.</returns>
    internal static string? Times(int maxEntries) => maxEntries > 1 ? maxEntries.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>What one more change of the card since the run started means for it: a person's move says more than a hands-off flag, which says more than another automated move.</summary>
    /// <param name="so">The reason so far, or null.</param>
    /// <param name="change">The change; null when the ledger has no event for that card version.</param>
    /// <param name="byRun">Whether the change is a move that another run's success made.</param>
    /// <returns>The reason the card stays, or null while only a PR was bound to it.</returns>
    internal static string? Stronger(string? so, EventEnvelope<string>? change, bool byRun)
    {
        var next = change?.Type switch
        {
            EventTypes.BoardCardPrBound => null,
            EventTypes.BoardCardFlagsSet => BoardAutoMoveReasons.HandsOff,
            _ when change is { } moved && BoardAutoChain.IsPerson(moved.Actor) => BoardAutoMoveReasons.MovedByPerson,
            _ when byRun => BoardAutoMoveReasons.MovedByWorkflow,
            _ => BoardAutoMoveReasons.MovedMeanwhile,
        };
        return Rank(next) > Rank(so) ? next : so;

        static int Rank(string? reason) => reason switch
        {
            null => 0,
            BoardAutoMoveReasons.MovedMeanwhile => 1,
            BoardAutoMoveReasons.MovedByWorkflow => 2,
            BoardAutoMoveReasons.HandsOff => 3,
            _ => 4,
        };
    }
}
