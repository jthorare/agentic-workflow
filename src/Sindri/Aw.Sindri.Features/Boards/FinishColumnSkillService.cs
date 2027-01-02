using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Takes the word of a card's own agent on the skill its column sent to it, and starts what follows (<see cref="ColumnOutcomeRouter"/>).</summary>
[AwUngatedCommand]
internal sealed class FinishColumnSkillService(BoardBindings store, ICardWakes wakes, CardCallerAgent agent, ColumnOutcomeRouter router, ICommandGate commandGate)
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

        var recorded = await router.Record(card.Value, caller.Value.Launch, request, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        // why: the word is kept, so an agent that hangs up now must not leave the card between two columns; a process stop still ends it
        var routed = await router.Route(recorded.Value, commandGate.Stopping).ConfigureAwait(false);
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
}
