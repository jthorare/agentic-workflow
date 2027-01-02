using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Puts the agent a person chose in the place of the card's own one, in the same worktree (issue 5696), under the card's lock. What can refuse is asked
/// first, then the old agent is stopped, then the new one is asked for: one worktree never has two agents.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardAgentSwitch(CardSwitchSeat seat, CardSwitchStop stop, ILaunchTakeovers takeovers, CardFirstAgent first, CardHandoff handoff, CardSwitchAuto? auto = null)
{
    /// <summary>Recovers failed switches and hands over card agents that hit a usage limit (issue 5696).</summary>
    internal async ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken)
    {
        if (auto is null)
        {
            return Unit.Value;
        }

        var fallback = await FallbackPass(auto, cancellationToken).ConfigureAwait(false);
        var limited = await LimitPass(auto, cancellationToken).ConfigureAwait(false);
        return fallback.IsError ? fallback : limited;
    }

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

    private static async ValueTask<Result<HashSet<string>>> TriedChain(
        CardSwitchAuto ctx, BoardCardDetail card, LaunchRow current, ItemOpenRequested request, CancellationToken cancellationToken)
    {
        var tried = new HashSet<string>(StringComparer.Ordinal) { current.Target.Value };
        var anchors = new HashSet<LaunchId> { current.Id };
        var cur = request;
        for (var hop = 0; hop < MaxChainHops; hop++)
        {
            var step = await PreviousInChain(ctx, card.Card.Id, cur, cancellationToken).ConfigureAwait(false);
            if (step.IsError || step.Value.Previous is not { } prev)
            {
                return step.IsError ? step.Error : await WithFailedAttempts(ctx, card, anchors, tried, cancellationToken).ConfigureAwait(false);
            }

            if (step.Value.Limited)
            {
                _ = tried.Add(prev.Target.Value);
                _ = anchors.Add(prev.Launch);
            }

            cur = prev;
        }

        return await WithFailedAttempts(ctx, card, anchors, tried, cancellationToken).ConfigureAwait(false);
    }

    // why: a failed auto-limit takeover from any launch in this chain already proved that target cannot start here
    private static async ValueTask<Result<HashSet<string>>> WithFailedAttempts(
        CardSwitchAuto ctx, BoardCardDetail card, HashSet<LaunchId> anchors, HashSet<string> tried, CancellationToken cancellationToken)
    {
        var own = await ctx.Own.Of(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        foreach (var (_, row) in own.Value.Where(static o => o.Row is { State: LaunchState.Failed, Mode: LaunchMode.Open }))
        {
            var req = await ReadRequest(ctx, row!.Id, cancellationToken).ConfigureAwait(false);   // why: filtered to non-null Row
            if (req.IsError)
            {
                return req.Error;
            }

            if (req.Value is { TakesOverFrom: { } from } && anchors.Contains(from))
            {
                _ = tried.Add(row.Target.Value);
            }
        }

        return tried;
    }

    private static async ValueTask<Result<(ItemOpenRequested? Previous, bool Limited)>> PreviousInChain(
        CardSwitchAuto ctx, BoardCardId card, ItemOpenRequested cur, CancellationToken cancellationToken)
    {
        if (cur.Resumes is { } resumed)
        {
            var prev = await ReadRequest(ctx, resumed, cancellationToken).ConfigureAwait(false);
            return prev.IsError ? prev.Error : (prev.Value, false);
        }

        if (cur.TakesOverFrom is not { } from)
        {
            return (null, false);
        }

        var limited = await AlreadyNoted(ctx, card, LimitNoteId(from), cancellationToken).ConfigureAwait(false);
        if (limited.IsError || !limited.Value)
        {
            return limited.IsError ? limited.Error : (null, false);
        }

        var prevReq = await ReadRequest(ctx, from, cancellationToken).ConfigureAwait(false);
        return prevReq.IsError ? prevReq.Error : (prevReq.Value, true);
    }
}
