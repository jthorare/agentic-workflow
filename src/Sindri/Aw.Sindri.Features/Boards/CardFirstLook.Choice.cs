using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Choice matching for <see cref="CardFirstLook"/>: compares the card's active or starting holder against a chosen agent, model and effort.</summary>
internal sealed partial class CardFirstLook
{
    /// <summary>Which agent <paramref name="card"/> gets for a new conversation when nothing was chosen for it. Fails closed on an invalid profile.</summary>
    internal ValueTask<Result<string>> DefaultOf(BoardCardRow card, CancellationToken cancellationToken) =>
        CardAgents.Of(card, profiles, cancellationToken);

    /// <summary>The same for read and formatting surfaces (#3435): an invalid profile degrades to Claude Code.</summary>
    internal ValueTask<Result<string>> DefaultForRead(BoardCardRow card, CancellationToken cancellationToken) =>
        CardAgents.OfForRead(card, profiles, cancellationToken);

    /// <summary>Whether the card's seat is open for a person to choose and start a new agent (issue 7468).</summary>
    internal ValueTask<Result<FirstStart?>> ForSeat(BoardCardDetail card, bool lost, bool pressed, CancellationToken cancellationToken) =>
        Look(card, (lost, pressed, Chosen: null, AnyAgent: true), stopped: null, cancellationToken);

    /// <summary>The effort recorded for <paramref name="launch"/>, or null when none was chosen.</summary>
    internal ValueTask<Result<string?>> EffortOf(LaunchId launch, CancellationToken cancellationToken) =>
        LaunchEfforts.Read(ledger, events, launch, cancellationToken);

    /// <summary>Refuses a chosen agent, model or effort where an agent or conversation of another kind holds the card.</summary>
    internal async ValueTask<Result<Unit>> Choosable(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken, bool pressed = false)
    {
        var found = await Look(card, lost: pressed, cancellationToken, pressed, chosen: message.Agent).ConfigureAwait(false);
        if (found.IsError || found.Value is { Asked: false })
        {
            return found.IsError ? found.Error : Unit.Value;
        }

        var holder = await Holder(card, found.Value, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        if (SameHolder(holder.Value, message))
        {
            return Unit.Value;
        }

        var label = await ChosenLabel(card, holder.Value.Agent, message, cancellationToken).ConfigureAwait(false);
        return label.IsError
            ? label.Error
            : SindriErrors.WakeNotBuilt.With($"The card already has an agent or a conversation that differs from {label.Value}, and only the card's own agent can be switched here; nothing was sent or started (fix: for a workflow step use sindri wf switch <run> <node>, for another session put the work on a new card)");
    }

    private async ValueTask<Result<string>> ChosenLabel(BoardCardDetail card, string? holder, NewCardWake message, CancellationToken cancellationToken)
    {
        var named = message.Agent ?? holder;
        var resolved = named is not null
            ? Results.Success(named)
            : await DefaultForRead(card.Card, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var name = CardAgents.Name(resolved.Value);
        var detail = string.Join(", ", new[] { message.Model, message.Effort }.Where(static v => v is not null));
        return detail.Length == 0 ? name : $"{name} ({detail})";
    }

    private static bool SameHolder((string? Agent, string? Model, string? Effort) holder, NewCardWake message) =>
        (message.Agent is null || string.Equals(holder.Agent, message.Agent, StringComparison.Ordinal))
        && (message.Model is null || string.Equals(holder.Model, message.Model, StringComparison.Ordinal))
        && (message.Effort is null || string.Equals(holder.Effort, message.Effort, StringComparison.Ordinal));

    // the kind, model and effort of the start that is asked for, else of the card's newest launch
    private ValueTask<Result<(string? Agent, string? Model, string? Effort)>> Holder(BoardCardDetail card, FirstStart? asked, CancellationToken cancellationToken) =>
        asked is not null ? AskedHolder(asked.Launch, cancellationToken) : NewestHolder(card, cancellationToken);

    private async ValueTask<Result<(string? Agent, string? Model, string? Effort)>> AskedHolder(LaunchId launch, CancellationToken cancellationToken)
    {
        var found = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is null)
        {
            return found.IsError ? found.Error : Results.Success<(string?, string?, string?)>((null, null, null));
        }

        var payload = events.Payload<ItemOpenRequested>(found.Value);
        return payload.IsError ? payload.Error : (payload.Value.Target.Value, payload.Value.Model, payload.Value.Effort);
    }

    private async ValueTask<Result<(string? Agent, string? Model, string? Effort)>> NewestHolder(BoardCardDetail card, CancellationToken cancellationToken)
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
        if (newest is null)
        {
            return Results.Success<(string?, string?, string?)>((null, null, null));
        }

        var effort = await EffortOf(newest.Id, cancellationToken).ConfigureAwait(false);
        return effort.IsError ? effort.Error : (newest.Target.Value, newest.Model, effort.Value);
    }
}
