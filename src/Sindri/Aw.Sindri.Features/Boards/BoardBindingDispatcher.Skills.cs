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
    // why: the words a card's Start shows for these refusals in the app; Sindri's own name card ids and API arguments
    private static readonly Dictionary<string, string> _plain = new(StringComparer.Ordinal)
    {
        [SindriErrors.WakeQueueFull.Code] = "Too many messages wait for this card. Try again when the agent has taken one.",
        [SindriErrors.WakeAgentUnavailable.Code] = "The agent's app isn't installed or signed in on this computer. Sign in to it, then try again.",
        [SindriErrors.WakeOutOfUsage.Code] = "The agent is out of usage. Try again when it resets.",
        [SindriErrors.WakeTriesUsed.Code] = "Three tries on this card failed. Look at its last agent before you try again.",
        [SindriErrors.WakeNoRepo.Code] = "Choose a repository, and the agent starts there.",
        [SindriErrors.WakeSkillValue.Code] = "The card lacks a value a skill needs, such as a ticket or a pull request. Add it, then try again.",
    };

    // why: a move Sindri made itself sends the column's skill and starts no workflow
    private static IReadOnlyList<BoardBindingRow> Rules(BoardBindingTransition transition, IReadOnlyList<BoardBindingRow> bindings) =>
        transition.SkillsOnly ? [.. bindings.Where(static b => b.Skills is not null)] : bindings;

    private async ValueTask<Result<List<SkillPlan>>> PlanSkills(
        IEnumerable<BoardBindingRow> bindings, PlanContext context, List<BoardBindingDispatchEntry> skipped, CancellationToken ct)
    {
        List<SkillPlan> skills = [];

        // why: a card that was just added has no column it came from, and adding many at once would start as many agents
        foreach (var binding in bindings.Where(b => b.Skills is not null && context.Transition.FromColumn is not null))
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
        var skill = new ColumnSkill(plan.Card.Id, plan.Skill.Skill, plan.Skill.Input, key) { Output = plan.Skill.Output, Stay = plan.Entry };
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

    // why: the ledger keeps this for good, so another error's text, which can name a path, stays out
    private static string Said(Error error)
    {
        // why: our sentence for a missing skill names the skill and nothing of this computer
        var why = _plain.GetValueOrDefault(error.Code)
            ?? (string.Equals(error.Code, SindriErrors.WakeSkillMissing.Code, StringComparison.Ordinal) ? error.Message.TrimEnd('.') + "." : "The card's agent could not be told.");
        return why + " Then move the card out of the column and back.";
    }

    private sealed record SkillPlan(BoardBindingRow Binding, BoardCardRow Card, BoardColumnSkill Skill, long Entry);
}
