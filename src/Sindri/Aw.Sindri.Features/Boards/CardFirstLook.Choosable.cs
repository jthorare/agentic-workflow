using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class CardFirstLook
{
    /// <summary>Refuses a chosen agent where an agent or conversation of another kind holds the card.</summary>
    internal async ValueTask<Result<Unit>> Choosable(BoardCardDetail card, string agent, CancellationToken cancellationToken, bool pressed = false)
    {
        var found = await Look(card, lost: pressed, cancellationToken, pressed, chosen: agent).ConfigureAwait(false);
        if (found.IsError || found.Value is { Asked: false })
        {
            return found.IsError ? found.Error : Unit.Value;
        }

        var holder = await Holder(card, found.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        return string.Equals(holder.Value, agent, StringComparison.Ordinal)
            ? Unit.Value
            : SindriErrors.WakeNotBuilt.With($"The card already has an agent or a conversation of another kind than {CardAgents.Name(agent)}, and only the card's own agent can be switched here; nothing was sent or started (fix: for a workflow step use sindri wf switch <run> <node>, for another session put the work on a new card)");
    }

    // the kind of the start that is asked for, else of the card's newest launch
    private async ValueTask<Result<string?>> Holder(BoardCardDetail card, FirstStart? asked, CancellationToken cancellationToken)
    {
        if (asked is null)
        {
            return await LatestHolder(card, cancellationToken).ConfigureAwait(false);
        }

        var found = await ledger.ByKey(Key(asked.Launch), cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is null)
        {
            return found.IsError ? found.Error : Results.Success<string?>(value: null);
        }

        var payload = events.Payload<ItemOpenRequested>(found.Value);
        return payload.IsError ? payload.Error : payload.Value.Target.Value;
    }

    private async ValueTask<Result<string?>> LatestHolder(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        return CardSessionLinks.OfCard(card, listed.Value, runs.Value)
            .Where(l => l.StartedProcess || LaunchRules.InFlight(l, proof.Now))
            .MaxBy(static l => l.Sequence)?.Target.Value;
    }
}
