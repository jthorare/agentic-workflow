using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What follows an agent's word on its column's skill: the column's next skill, a move to the column the rule names for that word, or a card that stays and asks the
/// person. The decision and the move are under the card's lock, and nothing follows when the card left the stay the word is about.
/// </summary>
internal sealed partial class ColumnOutcomeRouter(BoardBindings store, IBoardCards cards, ICardAutomationGate gate, ICardColumnEntry entries, BoardBindingDispatcher dispatcher, ICallerContextAccessor callers, ITextScrubber scrubber)
{
    private const int NoteMax = 500;

    /// <summary>Keeps the agent's word; the caller holds the card's lock.</summary>
    internal async ValueTask<Result<ColumnOutcome>> Record(BoardCardId card, ColumnSequence run, DateTimeOffset? shown, string? note, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = note is null ? null : scrubber.Scrub(note);
        said = said?.Length > NoteMax ? said[..NoteMax] : said;
        var reported = new BoardColumnReported(card, run.Entry, run.Position, run.Reported.GetValueOrDefault(), said);
        var entry = store.Events.Entry(EventTypes.BoardColumnReported, reported, string.Create(CultureInfo.InvariantCulture, $"board.column.reported:{card.Value}:{run.Entry}:{run.Position}:{run.Reported}:{shown?.UtcTicks}"));
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : new ColumnOutcome(card, run, reported.Report, said, appended.Value.Sequence);
    }

    /// <summary>Does what follows from a kept word; it takes the card's lock itself.</summary>
    internal async ValueTask<Result<Unit>> Route(ColumnOutcome outcome, CancellationToken cancellationToken)
    {
        // why: the chain of automatic moves counts every move that no person made, and the history says who made it
        using var entered = callers.EnterService("columns");
        var decided = await gate.Automated(outcome.Card, (card, ct) => Decide(outcome, card, ct), cancellationToken).ConfigureAwait(false);
        if (decided.IsError)
        {
            return string.Equals(decided.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
                ? await Stay(outcome, "The card is hands-off, so nothing follows.", cancellationToken).ConfigureAwait(false)
                : decided.Error;
        }

        // why: the dispatcher and the sender take the card's lock themselves
        return decided.Value switch
        {
            { Next: { } rule, Card: { } card } => Told(await dispatcher.SendNext(rule, card, outcome.Run, cancellationToken).ConfigureAwait(false)),
            { Moved: { } moved } => Told(await dispatcher.DispatchDetailed(moved, cancellationToken).ConfigureAwait(false)),
            _ => Unit.Value,
        };
    }

    private async ValueTask<Result<Step>> Decide(ColumnOutcome outcome, BoardCardRow card, CancellationToken cancellationToken)
    {
        var here = await StillHere(outcome, cancellationToken).ConfigureAwait(false);
        if (here.IsError || !here.Value)
        {
            return here.IsError ? here.Error : new Step();
        }

        var rules = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (rules.IsError)
        {
            return rules.Error;
        }

        var rule = rules.Value.FirstOrDefault(r => r is { Skills: not null, Paused: false, Disabled: false } && string.Equals(r.Column, card.Column, StringComparison.OrdinalIgnoreCase));
        return rule is not null ? await Follow(outcome, rule, card, cancellationToken).ConfigureAwait(false)
            : Kept(await Stay(outcome, Why(outcome.Report, rule), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<Result<Step>> Follow(ColumnOutcome outcome, BoardBindingRow rule, BoardCardRow card, CancellationToken cancellationToken)
    {
        if (outcome is { Report: ColumnReport.Done, Run: var run } && run.Position < run.Skills.Count)
        {
            return new Step { Next = rule, Card = card };
        }

        return ColumnOutcomes.Destination(rule, outcome.Report) is { } column
            ? await Move(outcome, rule, (card, column), cancellationToken).ConfigureAwait(false)
            : Kept(await Stay(outcome, Why(outcome.Report, rule), cancellationToken).ConfigureAwait(false));
    }

    // why: a person who moved the card after the word was recorded has the last say
    private async ValueTask<Result<bool>> StillHere(ColumnOutcome outcome, CancellationToken cancellationToken)
    {
        var read = await cards.Get(outcome.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.Archived: false } card)
        {
            return read.IsError ? read.Error : false;
        }

        var entry = await entries.Current(card, cancellationToken).ConfigureAwait(false);
        return entry.IsError ? entry.Error : entry.Value.Entry == outcome.Run.Entry;
    }

    private async ValueTask<Result<Step>> Move(ColumnOutcome outcome, BoardBindingRow rule, (BoardCardRow Card, string Column) to, CancellationToken cancellationToken)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, to.Card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        if (BoardAutoChain.Stops(history.Value, to.Column, entered: false))
        {
            return Kept(await Settle(outcome, new BoardBindingSettled(outcome.Card, Moved: false, BoardAutoMoveReasons.ChainStopped, to.Column), cancellationToken).ConfigureAwait(false));
        }

        var moved = await cards.Move(new BoardCardMoving(to.Card.Id, to.Column, to.Card.Version, Automated: true), cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new Step { Moved = new BoardBindingTransition(to.Card.Id, moved.Value.Card.Version, BoardBindingRules.EventEnter, to.Card.Column, to.Column, OriginBinding: rule.Id) { SkillsOnly = true } };
    }

    private static string Why(ColumnReport report, BoardBindingRow? rule) =>
        report == ColumnReport.Blocked ? "The agent can't go on."
        : report == ColumnReport.NeedsAnswer ? "The agent waits for your answer."
        : rule is null ? "This column's rule is off, so nothing follows."
        : "This column names no next column for that. Move the card by hand.";

    // "review ended with findings. This column names no next column for that. The agent says: ..."
    private ValueTask<Result<Unit>> Stay(ColumnOutcome outcome, string why, CancellationToken cancellationToken)
    {
        var said = string.IsNullOrWhiteSpace(outcome.Note) ? string.Empty : $" The agent says: {Blanks.Replace(outcome.Note, " ").Trim()}";
        var text = $"{outcome.Run.Skills[outcome.Run.Position - 1].Skill} ended with {ColumnOutcomes.Word(outcome.Report)}. {why}{said}";
        return Settle(outcome, new BoardBindingSettled(outcome.Card, Moved: false, BoardAutoMoveReasons.OutcomeStays) { Detail = text }, cancellationToken);
    }

    private async ValueTask<Result<Unit>> Settle(ColumnOutcome outcome, BoardBindingSettled decision, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"board.column.outcome:{outcome.Card.Value}:{outcome.Sequence}");
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, decision, key), grant, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : Unit.Value;
    }

    private static Result<Step> Kept(Result<Unit> said) => said.IsError ? said.Error : new Step();

    private static Result<Unit> Told<T>(Result<T> sent) => sent.IsError ? sent.Error : Unit.Value;

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Blanks { get; }

    // the skill to send next, or the move that was made; neither when the card stays
    private sealed record Step
    {
        internal BoardBindingRow? Next { get; init; }

        internal BoardCardRow? Card { get; init; }

        internal BoardBindingTransition? Moved { get; init; }
    }
}
