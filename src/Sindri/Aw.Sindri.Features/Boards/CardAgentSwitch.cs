using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Puts the agent a person chose in the place of the card's own one, in the same worktree (issue 5696), under the card's lock. What can refuse is asked
/// first, then the old agent is stopped, then the new one is asked for: one worktree never has two agents.
/// </summary>
internal sealed class CardAgentSwitch(CardSwitchSeat seat, CardSwitchStop stop, ILaunchTakeovers takeovers, CardFirstAgent first, CardHandoff handoff)
{
    /// <summary>What became of a message that chooses an agent, model or effort: the switch or a refusal; null when the choice changes nothing on the card.</summary>
    internal ValueTask<Result<CardAgentTold?>?> Take(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, CancellationToken cancellationToken) =>
        message.Agent is null && message.Model is null && message.Effort is null ? ValueTask.FromResult<Result<CardAgentTold?>?>(null) : Decide(card, message, scrub, cancellationToken);

    private async ValueTask<Result<CardAgentTold?>?> Decide(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        var free = await first.Choosable(card, message, cancellationToken).ConfigureAwait(false);
        var holder = await seat.Holder(card, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        if (holder.Value.Starting)
        {
            return free.IsError ? CardSwitchStop.Busy(CardWaits.Starting) : (Result<CardAgentTold?>?)null;
        }

        if (holder.Value.Old is not { } old)
        {
            return free.IsError ? free.Error : (Result<CardAgentTold?>?)null;
        }

        var oldEffort = await first.EffortOf(old.Id, cancellationToken).ConfigureAwait(false);
        if (oldEffort.IsError)
        {
            return oldEffort.Error;
        }

        if (SameSeat(old, oldEffort.Value, message))
        {
            return null;
        }

        // why: with no folder to go on in, a conversation that can't be resumed is replaced as before; every other one stays
        var place = await takeovers.Of(old.Id, card.Card.Id, old.Item, cancellationToken).ConfigureAwait(false);
        return place.IsError && free.IsSuccess
            ? null
            : await Checked(card, message, (old, holder.Value.Beside, place), scrub, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The answer for a message that comes while the new agent of a switch is on its way: it waits for that one. Null when none is.</summary>
    internal ValueTask<Result<CardAgentTold>?> Arriving(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken) => seat.Arriving(card, message, cancellationToken);

    // why: nothing is stopped or kept until every one of these has passed
    private async ValueTask<Result<CardAgentTold?>> Checked(
        BoardCardDetail card, NewCardWake message, (LaunchRow Old, LaunchRow? Beside, Result<LaunchTakeover> Place) at, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        var plan = await first.Plan(card, message, at.Old, cancellationToken).ConfigureAwait(false);
        if (plan.IsError || at.Place.IsError)
        {
            return plan.IsError ? plan.Error : at.Place.Error;
        }

        if (at.Beside is { } other)
        {
            return SindriErrors.WakeAgentUnreachable.With($"Another agent of this card runs too, so nothing was switched (fix: look at {other.Id.Value} and end it first)");
        }

        var waits = await stop.Waits(card.Card.Id, at.Old, message, cancellationToken).ConfigureAwait(false);
        if (waits.IsError)
        {
            return waits.Error;
        }

        var stopped = await stop.End(card.Card.Id, at.Old, cancellationToken).ConfigureAwait(false);
        return stopped.IsError ? stopped.Error : await Start(card, message, (plan.Value, at.Place.Value), scrub).ConfigureAwait(false);
    }

    // why: no cancellation once the old agent is stopped: a caller that hangs up must not leave the card without an agent
    private async ValueTask<Result<CardAgentTold?>> Start(BoardCardDetail card, NewCardWake message, (CardSwitchPlan Plan, LaunchTakeover Place) to, Func<string, string> scrub)
    {
        var notes = await handoff.Of(card, to.Place, CancellationToken.None).ConfigureAwait(false);
        var told = await first.Switch(card, message, to.Plan with { Handoff = notes }, scrub, CancellationToken.None).ConfigureAwait(false);
        if (told.IsError)
        {
            return told.Error;
        }

        await seat.Shown(CancellationToken.None).ConfigureAwait(false);
        return told.Value with { Note = Note(to.Plan, to.Place.Old, message.Model, message.Effort) };
    }

    private static bool SameSeat(LaunchRow old, string? oldEffort, NewCardWake message) =>
        string.Equals(old.Target.Value, message.Agent ?? old.Target.Value, StringComparison.Ordinal)
        && (message.Model is null || string.Equals(old.Model, message.Model, StringComparison.Ordinal))
        && (message.Effort is null || string.Equals(oldEffort, message.Effort, StringComparison.Ordinal));

    private static string Note(CardSwitchPlan plan, LaunchRow old, string? model, string? effort)
    {
        var detail = string.Join(", ", new[] { model, effort }.Where(static v => v is not null));
        var next = detail.Length == 0 ? CardAgents.Name(plan.Agent) : $"{CardAgents.Name(plan.Agent)} ({detail})";
        return string.Equals(plan.Agent, old.Target.Value, StringComparison.Ordinal)
            ? $"{next} takes over in the same worktree."
            : $"{next} takes over from {CardAgents.Name(old.Target.Value)} in the same worktree.";
    }
}
