using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <content>What the card does next: it moves, its column's first skill goes out, or it stays.</content>
internal sealed partial class BoardRunOutcomes
{
    private async ValueTask<Result<Outcome>> Advance(
        WorkflowRunId run, BoardRunTrigger trigger, Ending ending, BoardRunFacts facts, CancellationToken cancellationToken)
    {
        var reason = BoardRunOutcomeRules.Decide(trigger, facts);
        if (string.Equals(reason, BoardAutoMoveReasons.OutcomeStays, StringComparison.Ordinal))
        {
            return ending == Ending.Done
                ? new Outcome(reason) { Detail = "The column's workflow is done, and the column names no next column. Move the card by hand." }
                : new Outcome(BoardAutoMoveReasons.NotDone);
        }

        var destination = facts.Binding?.OutcomeDestination;
        if (destination is null || !string.Equals(reason, BoardAutoMoveReasons.Moved, StringComparison.Ordinal))
        {
            var stopped = string.Equals(reason, BoardAutoMoveReasons.ChainStopped, StringComparison.Ordinal);
            return new Outcome(reason, destination) { Detail = stopped ? BoardRunOutcomeRules.Times(facts.MaxEntries) : null };
        }

        if (ending != Ending.Done)
        {
            return new Outcome(BoardAutoMoveReasons.NotDone);   // why: said only of a card that would have moved; every other reason it stays comes first
        }

        var asked = new BoardCardMoving(facts.Card.Id, destination, facts.Card.Version, Automated: true) { Run = run };
        var moved = await cards.Move(asked, cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new Outcome(reason, destination, Transition(trigger, (facts.Card.Id, moved.Value.Card.Version), facts.Card.Column, destination), MovedNow: true);
    }

    private async ValueTask<Result<Outcome>> HandOver(BoardRunTrigger trigger, BoardRunFacts facts, CancellationToken cancellationToken)
    {
        var reason = BoardRunOutcomeRules.DecideSkills(trigger, facts);
        if (!string.Equals(reason, BoardAutoMoveReasons.NeedsSkill, StringComparison.Ordinal) || facts.Binding is not { Skills: [var first, ..] } rule)
        {
            var none = string.Equals(reason, BoardAutoMoveReasons.OutcomeStays, StringComparison.Ordinal);
            return new Outcome(reason) { Detail = none ? "The column's workflow asks for a skill, and the column has none. Move the card by hand." : null };
        }

        var planned = await dispatcher.PlanFirst(rule, first, facts.Card, cancellationToken).ConfigureAwait(false);
        return planned.IsError ? planned.Error : new Outcome(reason, rule.Column) { Skill = planned.Value };
    }

    private enum Ending
    {
        Done,
        Undone,
        NeedsSkill,
    }
}
