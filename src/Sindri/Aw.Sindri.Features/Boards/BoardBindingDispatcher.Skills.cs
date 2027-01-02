using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>A rule with skills: a card that enters gets the column's first skill, at once or when the rule's workflow asks for it (<see cref="BoardBindingDispatcher"/>, continued).</summary>
internal sealed partial class BoardBindingDispatcher
{
    // why: the words a card's Start shows for these refusals in the app; Sindri's own name card ids and API arguments
    private static readonly Dictionary<string, string> _plain = new(StringComparer.Ordinal)
    {
        [SindriErrors.WakeQueueFull.Code] = CardRefusalWords.QueueFull,
        [SindriErrors.WakeUncertainEarlier.Code] = CardRefusalWords.UncertainEarlier,
        [SindriErrors.WakeAgentUnavailable.Code] = CardRefusalWords.AgentUnavailable,
        [SindriErrors.WakeOutOfUsage.Code] = CardRefusalWords.OutOfUsage,
        [SindriErrors.WakeTriesUsed.Code] = CardRefusalWords.TriesUsed,
        [SindriErrors.WakeNoRepo.Code] = CardRefusalWords.ChooseRepository,
        [SindriErrors.WakeSkillValue.Code] = CardRefusalWords.SkillValueMissing,
    };

    // why: a move Sindri made itself sends the column's skill and starts no workflow
    private static IReadOnlyList<BoardBindingRow> Rules(BoardBindingTransition transition, IReadOnlyList<BoardBindingRow> bindings) =>
        transition.SkillsOnly ? [.. bindings.Where(static b => b.Skills is not null)] : bindings;

    // why: a column's own rule that pins a workflow sends its skills when the run asks for them (BoardRunOutcomes), not beside it
    private static bool RunsWorkflow(BoardBindingRow binding, BoardBindingTransition transition) =>
        binding.Skills is null || (binding.Workflow is not null && !transition.SkillsOnly);

    private async ValueTask<Result<List<SkillPlan>>> PlanSkills(
        IEnumerable<BoardBindingRow> bindings, PlanContext context, List<BoardBindingDispatchEntry> skipped, CancellationToken ct)
    {
        List<SkillPlan> skills = [];

        // why: a card that was just added has no column it came from, and adding many at once would start as many agents
        foreach (var binding in bindings.Where(b => !RunsWorkflow(b, context.Transition) && context.Transition.FromColumn is not null))
        {
            var planned = await PlanSkill(binding, context, ct).ConfigureAwait(false);
            if (planned.IsError)
            {
                return planned.Error;
            }

            if (planned.Value.Entry is { } skip)
            {
                skipped.Add(skip);
            }

            if (planned.Value.Plan is { } skill)
            {
                skills.Add(skill);
            }
        }

        return skills;
    }

    private async ValueTask<Result<(BoardBindingDispatchEntry? Entry, SkillPlan? Plan)>> PlanSkill(BoardBindingRow binding, PlanContext context, CancellationToken ct)
    {
        var decision = BoardBindingRules.Evaluate(binding, context.Card, context.Board, context.Transition, State(binding, context));
        if (!decision.ShouldDispatch || binding.Skills is not [var first, ..])
        {
            return (SkipEntry(binding, decision), null);
        }

        var planned = await PlanFirst(binding, first, context.Card, ct).ConfigureAwait(false);
        return planned.IsError ? planned.Error : (null, planned.Value);
    }

    /// <summary>The column's first skill for the stay <paramref name="row"/> is in now. Plan it under the card's lock and send it (<see cref="SendPlanned"/>) after: the sender takes the lock itself and drops a line of an earlier stay.</summary>
    internal async ValueTask<Result<SkillPlan>> PlanFirst(BoardBindingRow rule, BoardColumnSkill first, BoardCardRow row, CancellationToken ct)
    {
        var detail = await cards.Get(row.Id, ct).ConfigureAwait(false);
        if (detail.IsError || detail.Value is not { } card)
        {
            return detail.IsError ? detail.Error : SindriErrors.CardNotFound.With($"No card {row.Id.Value}");
        }

        // why: the one count the line's own stamp and the agent's brief use too, so a restored card gets one number everywhere
        var entry = await columnEntries.Current(card, ct).ConfigureAwait(false);
        return entry.IsError ? entry.Error : new SkillPlan(rule, row, first, entry.Value.Entry);
    }

    internal async ValueTask<Result<BoardBindingDispatchEntry>> SendPlanned(SkillPlan plan, CancellationToken ct) =>
        store.Held.Current is { } grant ? await Send(plan, grant, ct).ConfigureAwait(false) : BoardBindings.NotRunning();

    private static BoardBindingWorkflowState State(BoardBindingRow binding, PlanContext context)
    {
        var active = context.ActiveMap.GetValueOrDefault(binding.Workflow?.Value ?? string.Empty);
        return new BoardBindingWorkflowState(active?.Record?.ActiveRevision, active?.SpecHash);
    }

    /// <summary>Sends the skill after the one that <paramref name="run"/> says is done, from the list the card entered the column with.</summary>
    internal async ValueTask<Result<BoardBindingDispatchEntry>> SendNext(BoardBindingRow rule, BoardCardRow card, ColumnSequence run, CancellationToken ct) =>
        await SendPlanned(
            new SkillPlan(rule, card, run.Skills[run.Position], run.Entry) { Skills = run.Skills, Position = run.Position + 1 }, ct).ConfigureAwait(false);

    // why: the key names the stay in the column, so a repeat sends nothing twice and a move back sends again; the try stays 1
    private async ValueTask<Result<BoardBindingDispatchEntry>> Send(SkillPlan plan, LeaseGrant grant, CancellationToken ct)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"column:{plan.Binding.Id.Value}:{plan.Entry}:1:{plan.Position}");
        var skill = new ColumnSkill(plan.Card.Id, plan.Skill.Skill, plan.Skill.Input, key) { Output = plan.Skill.Output, Args = plan.Skill.Args, Stay = plan.Entry, Outcomes = ColumnOutcomes.Asked(plan.Binding, plan.Position < plan.Skills.Count) };
        var sent = await columns.Send(skill, ct).ConfigureAwait(false);
        if (!sent.IsError)
        {
            var started = await Started(plan, key, sent.Value.Outcome, grant, ct).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }

            return new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: sent.Value.Outcome is not "cancelled", Deduplicated: false, Code: sent.Value.Outcome);
        }

        // why: the move stays made, so the card is where it says why nothing was sent
        var refused = new BoardBindingSettled(plan.Card.Id, Moved: false, BoardAutoMoveReasons.SkillNotSent, plan.Binding.Column) { Detail = Said(sent.Error) };
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, refused, "board.column.skill.refused:" + key), grant, ct).ConfigureAwait(false);
        return recorded.IsError
            ? recorded.Error
            : new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: false, Deduplicated: false, sent.Error.Code, sent.Error.Message);
    }

    // why: what the agent may report about, written only for a line that went out or waits
    private async ValueTask<Result<Unit>> Started(SkillPlan plan, string key, string outcome, LeaseGrant grant, CancellationToken ct)
    {
        if (string.Equals(outcome, "cancelled", StringComparison.Ordinal))
        {
            return Unit.Value;
        }

        var started = new BoardColumnStarted(plan.Card.Id, plan.Entry, plan.Skills, ColumnSkills.Request(plan.Card.Id, key)) { Position = plan.Position > 1 ? plan.Position : null };
        var once = string.Create(CultureInfo.InvariantCulture, $"board.column.started:{plan.Card.Id.Value}:{plan.Binding.Id.Value}:{plan.Entry}{(plan.Position > 1 ? $":{plan.Position}" : string.Empty)}");
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardColumnStarted, started, once), grant, ct).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : Unit.Value;
    }

    // a card that came back on its own to a column it already entered on its own as often as it may starts nothing, neither for the column it left nor for the one it entered (issue 5567); the decision is recorded, so the card says why
    // why: a column's skill moves a card whatever Auto-move says, so its circle stops with Auto-move off too; a workflow rule starts then as before, unless a workflow's step made the move
    private async ValueTask<Result<DispatchBatch>> StopChain(BoardCardRow card, int maxEntries, bool autoMove, DispatchBatch batch, CancellationToken ct)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, ct).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        // why: a workflow's own 'board_card_move' step can close a circle whatever Auto-move says, so its moves start no workflow either
        var stopsWorkflows = autoMove || MovedByWorkflow(history.Value);
        if ((!stopsWorkflows && batch.Skills.Count == 0) || !BoardAutoChain.Stops(history.Value, card.Column, entered: true, maxEntries))
        {
            return batch;
        }

        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var decision = new BoardBindingSettled(card.Id, Moved: false, BoardAutoMoveReasons.ChainStopped, card.Column) { Detail = BoardRunOutcomeRules.Times(maxEntries) };
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, decision, BoardRunOutcomeRules.Key(card)), grant, ct).ConfigureAwait(false);
        return recorded.IsError
            ? recorded.Error
            : new DispatchBatch([.. batch.ImmediateEntries, new BoardBindingDispatchEntry("*", Dispatched: false, Deduplicated: false, Code: BoardAutoMoveReasons.ChainStopped, Reason: BoardAutoMoveReasons.Text(decision.Reason, decision.Column, decision.Detail))], stopsWorkflows ? [] : batch.Plans);
    }

    private static bool MovedByWorkflow(IReadOnlyList<BoardCardHistoryRow> history) =>
        string.Equals(history.Where(static l => l.Change == BoardCardChange.Moved).MaxBy(static l => l.Sequence)?.Actor, WorkflowBoardCardMover.Actor, StringComparison.Ordinal);

    // the history line that put the card where it is
    private async ValueTask<Result<long>> LastMove(BoardCardRow card, CancellationToken ct)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, ct).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var move = history.Value.Where(static line => line.Change is BoardCardChange.Added or BoardCardChange.Moved or BoardCardChange.Reopened)
            .MaxBy(static line => line.Sequence);
        return move is null || !string.Equals(move.Column, card.Column, StringComparison.OrdinalIgnoreCase)
            ? SindriErrors.CardConflict.With("The card's move history has not caught up.")
            : move.Sequence;
    }

    // why: the ledger keeps this for good, so another error's text, which can name a path, stays out
    private static string Said(Error error)
    {
        // why: our sentence for a missing skill names the skill and nothing of this computer
        var why = _plain.GetValueOrDefault(error.Code)
            ?? (string.Equals(error.Code, SindriErrors.WakeSkillMissing.Code, StringComparison.Ordinal) ? error.Message.TrimEnd('.') + "." : "The card's agent could not be told.");
        return why + " Then move the card out of the column and back.";
    }

    internal sealed record SkillPlan(BoardBindingRow Binding, BoardCardRow Card, BoardColumnSkill Skill, long Entry)
    {
        internal IReadOnlyList<BoardColumnSkill> Skills { get; init; } = Binding.Skills ?? [];

        internal int Position { get; init; } = 1;
    }
}
