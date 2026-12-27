using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>A rule with skills: a card that enters gets the column's first skill and no run starts (<see cref="BoardBindingDispatcher"/>, continued).</summary>
internal sealed partial class BoardBindingDispatcher
{
    private static readonly string[] _ourRefusals = [SindriErrors.WakeSkillMissing.Code, SindriErrors.WakeSkillValue.Code, SindriErrors.WakeQueueFull.Code];

    private async ValueTask<Result<List<SkillPlan>>> PlanSkills(
        IEnumerable<BoardBindingRow> bindings, PlanContext context, List<BoardBindingDispatchEntry> skipped, CancellationToken ct)
    {
        List<SkillPlan> skills = [];
        foreach (var binding in bindings.Where(static b => b.Skills is not null))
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
        var decision = BoardBindingRules.Evaluate(binding, context.Card, context.Board, context.Transition, new BoardBindingWorkflowState(ActiveRevision: null, ActiveSpecHash: null));
        if (!decision.ShouldDispatch || binding.Skills is not [var first, ..])
        {
            return (SkipEntry(binding, decision), null);
        }

        var detail = await cards.Get(context.Card.Id, ct).ConfigureAwait(false);
        if (detail.IsError || detail.Value is not { } card)
        {
            return detail.IsError ? detail.Error : SindriErrors.CardNotFound.With($"No card {context.Card.Id.Value}");
        }

        // why: the one count the line's own stamp and the agent's brief use too, so a restored card gets one number everywhere
        var entry = await columnEntries.Current(card, ct).ConfigureAwait(false);
        return entry.IsError ? entry.Error : (null, new SkillPlan(binding, context.Card, first, entry.Value.Entry));
    }

    // why: the key names the stay in the column, so a repeat sends nothing twice and a move back sends again; the try and the position stay 1 until a skill can report
    private async ValueTask<Result<BoardBindingDispatchEntry>> Send(SkillPlan plan, LeaseGrant grant, CancellationToken ct)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"column:{plan.Binding.Id.Value}:{plan.Entry}:1:1");
        var skill = new ColumnSkill(plan.Card.Id, plan.Skill.Skill, plan.Skill.Input, key) { Output = plan.Skill.Output };
        var sent = await columns.Send(skill, ct).ConfigureAwait(false);
        if (!sent.IsError)
        {
            return new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: sent.Value.Outcome is not "cancelled", Deduplicated: false, Code: sent.Value.Outcome);
        }

        // why: the move stays made, so the card is where it says why nothing was sent
        var refused = new BoardBindingSettled(plan.Card.Id, Moved: false, BoardAutoMoveReasons.SkillNotSent, plan.Binding.Column) { Detail = Said(sent.Error) };
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, refused, "board.column.skill.refused:" + key), grant, ct).ConfigureAwait(false);
        return recorded.IsError
            ? recorded.Error
            : new BoardBindingDispatchEntry(plan.Binding.Id.Value, Dispatched: false, Deduplicated: false, sent.Error.Code, sent.Error.Message);
    }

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

    // why: the ledger keeps this for good, so only the sentences of our own refusals go in; another error's text can name a path
    private static string Said(Error error) => _ourRefusals.Contains(error.Code, StringComparer.Ordinal)
        ? $"{error.Code}: {error.Message}"
        : $"{error.Code}: the card's agent could not be told. Move the card out and back to try again.";

    private sealed record SkillPlan(BoardBindingRow Binding, BoardCardRow Card, BoardColumnSkill Skill, long Entry);
}
