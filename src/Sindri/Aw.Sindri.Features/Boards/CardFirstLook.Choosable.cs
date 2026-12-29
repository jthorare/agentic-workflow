using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class CardFirstLook
{
    /// <summary>Refuses a chosen agent or model where an agent or conversation of another kind holds the card.</summary>
    internal async ValueTask<Result<Unit>> Choosable(BoardCardDetail card, string? agent, string? model, CancellationToken cancellationToken, bool pressed = false)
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

        return SameHolder(holder.Value, agent, model)
            ? Unit.Value
            : SindriErrors.WakeNotBuilt.With($"The card already has an agent or a conversation that differs from {ChosenLabel(card, holder.Value.Agent, agent, model)}, and only the card's own agent can be switched here; nothing was sent or started (fix: for a workflow step use sindri wf switch <run> <node>, for another session put the work on a new card)");
    }

    private static string ChosenLabel(BoardCardDetail card, string? holder, string? agent, string? model) =>
        model is null ? CardAgents.Name(agent ?? holder ?? CardAgents.Of(card.Card)) : $"{CardAgents.Name(agent ?? holder ?? CardAgents.Of(card.Card))} ({model})";

    private static bool SameHolder((string? Agent, string? Model) holder, string? agent, string? model) =>
        (agent is null || string.Equals(holder.Agent, agent, StringComparison.Ordinal))
        && (model is null || string.Equals(holder.Model, model, StringComparison.Ordinal));

    // the kind and model of the start that is asked for, else of the card's newest launch
    private async ValueTask<Result<(string? Agent, string? Model)>> Holder(BoardCardDetail card, FirstStart? asked, CancellationToken cancellationToken)
    {
        if (asked is null)
        {
            return await LatestHolder(card, cancellationToken).ConfigureAwait(false);
        }

        var found = await ledger.ByKey(Key(asked.Launch), cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is null)
        {
            return found.IsError ? found.Error : Results.Success<(string?, string?)>((null, null));
        }

        var payload = events.Payload<ItemOpenRequested>(found.Value);
        return payload.IsError ? payload.Error : (payload.Value.Target.Value, payload.Value.Model);
    }

    private async ValueTask<Result<(string? Agent, string? Model)>> LatestHolder(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var newest = CardSessionLinks.OfCard(card, listed.Value, runs.Value)
            .Where(l => l.StartedProcess || LaunchRules.InFlight(l, proof.Now))
            .MaxBy(static l => l.Sequence);
        return (newest?.Target.Value, newest?.Model);
    }
}
