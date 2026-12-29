using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Takes the word of a card's own agent on the skill its column sent to it, and starts what follows (<see cref="ColumnOutcomeRouter"/>).</summary>
internal sealed class FinishColumnSkillService(BoardBindings store, IBoardCards cards, ICardColumnEntry columns, ICardWakes wakes, ICardAutomationGate gate, CardCallerAgent agent, ColumnOutcomeRouter router)
    : IService<FinishColumnSkillRequest, FinishColumnSkillResponse>
{
    public async ValueTask<Result<FinishColumnSkillResponse>> Handle(FinishColumnSkillRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = await agent.Read(cancellationToken).ConfigureAwait(false);
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = await Told(caller.Value, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var recorded = await gate.Owner(card.Value, ct => Record(card.Value, caller.Value.Launch, request, ct), cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        // why: the word is kept, so an agent that hangs up now must not leave the card between two columns
        var routed = await router.Route(recorded.Value, CancellationToken.None).ConfigureAwait(false);
        return routed.IsError ? routed.Error : new FinishColumnSkillResponse(card.Value.Value, recorded.Value.Run.Line());
    }

    // why: the card is the one whose column line went to this agent's conversation, so no argument names a card
    private async ValueTask<Result<BoardCardId>> Told(CardCallerAgent.Caller caller, CancellationToken cancellationToken)
    {
        var rows = await store.Views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        foreach (var row in rows.Value.Where(static r => r is { Archived: false, ColumnRun: not null }))
        {
            // why: the filter keeps only rows with a column run
            var line = await wakes.Find(row.ColumnRun!.Request, cancellationToken).ConfigureAwait(false);
            if (line.IsError)
            {
                return line.Error;
            }

            if (line.Value is { State: not (CardWakeState.Waiting or CardWakeState.Cancelled) } wake && wake.Launch is { } sent && caller.SpeaksFor(sent))
            {
                return row.Id;
            }
        }

        return SindriErrors.InvalidInput.With("no column skill was sent to this agent; nothing changed");
    }

    private async ValueTask<Result<ColumnOutcome>> Record(BoardCardId id, string launch, FinishColumnSkillRequest request, CancellationToken cancellationToken)
    {
        var read = await cards.Get(id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.ColumnRun: { } run } card)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {id.Value}");
        }

        var entry = await columns.Current(card, cancellationToken).ConfigureAwait(false);
        if (entry.IsError)
        {
            return entry.Error;
        }

        var finished = (run with { Launch = launch, Reported = Unrouted(card.Card, request.Outcome) ? null : run.Reported }).Finish(request.Skill.TrimStart('/'), request.Outcome, launch, entry.Value.Entry);
        return finished.IsError ? finished.Error : await router.Record(id, finished.Value, card.Card.AutoMove?.At, request.Note, cancellationToken).ConfigureAwait(false);
    }

    // why: every follow-up moves the card, sends a skill or replaces the card's line, so the line of a word that stands alone means Sindri stopped before it; the agent may say it again
    private static bool Unrouted(BoardCardRow card, ColumnReport report) =>
        card.ColumnRun?.Reported == report && string.Equals(card.AutoMove?.Reason, BoardAutoMoveReasons.ColumnSkill, StringComparison.Ordinal);
}
