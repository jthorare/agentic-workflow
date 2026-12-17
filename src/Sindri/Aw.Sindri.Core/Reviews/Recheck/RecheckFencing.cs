using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The generation fence for one key (issue 5222, PR 14). Deliveries are deduplicated, one generation is current per key, a
/// delivery that lands while collecting queues exactly one more read, and only the current generation's token may record.
/// A plan event at a card version already started is a duplicate, so two plan events at one version never both build.
/// Pure: the caller stores the slot and runs the read the step names.
/// </summary>
public static class RecheckFencing
{
    /// <summary>Offers one delivery.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="delivery">The delivery, for the slot's key.</param>
    /// <returns>The step: Started (with the new token), Joined, Queued or Duplicate.</returns>
    public static RecheckStep Offer(RecheckSlot slot, RecheckDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(delivery);
        if (delivery.Key != slot.Key)
        {
            throw new ArgumentException($"The delivery is for {delivery.Key.Value}, not {slot.Key.Value}.", nameof(delivery));
        }

        if (delivery.Source == RecheckSource.PlanIntake && delivery.CardVersion is null)
        {
            throw new ArgumentException("A plan event carries the card version it was planned at.", nameof(delivery));
        }

        if (delivery.CardVersion <= slot.CardVersion || slot.Seen.Contains(delivery.DeliveryId))
        {
            return new RecheckStep(slot, RecheckOutcome.Duplicate, Next: null, []);
        }

        // why: past the duplicate check a plan version is always newer than the recorded one
        var seen = slot with { Seen = [.. slot.Seen, delivery.DeliveryId], CardVersion = delivery.CardVersion ?? slot.CardVersion };
        return slot.Phase switch
        {
            RecheckPhase.Pending => new RecheckStep(seen, RecheckOutcome.Joined, Next: null, []),
            RecheckPhase.Collecting => new RecheckStep(seen with { MoreQueued = true }, RecheckOutcome.Queued, Next: null, []),
            RecheckPhase.Idle => Schedule(seen with { Seen = [delivery.DeliveryId] }, RecheckOutcome.Started),
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot.Phase, "Unknown recheck phase."),
        };
    }

    /// <summary>Starts collecting for a scheduled read.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="fence">The read's token.</param>
    /// <returns>The step: Collecting, or Stale with the slot unchanged.</returns>
    public static RecheckStep Begin(RecheckSlot slot, RecheckFence fence)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return Holds(slot, fence, RecheckPhase.Pending)
            ? new RecheckStep(slot with { Phase = RecheckPhase.Collecting }, RecheckOutcome.Collecting, Next: null, [])
            : new RecheckStep(slot, RecheckOutcome.Stale, Next: null, []);
    }

    /// <summary>Ends a read: accepts it when the target held still, drops it and schedules a fresh read when it moved.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="fence">The read's token.</param>
    /// <param name="before">The target before the first page.</param>
    /// <param name="after">The target after the last page.</param>
    /// <returns>The step: Accepted (with the queued read's token, if one landed meanwhile), Discarded (with the fresh read's token) or Stale.</returns>
    public static RecheckStep Finish(RecheckSlot slot, RecheckFence fence, TargetSnapshot before, TargetSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(before);
        if (!Holds(slot, fence, RecheckPhase.Collecting))
        {
            return new RecheckStep(slot, RecheckOutcome.Stale, Next: null, []);
        }

        if (before.Moved(after).Count > 0)
        {
            return Schedule(slot, RecheckOutcome.Discarded);
        }

        // why: re-reading can't make an unreadable diff or merge base readable, so unknown is recorded as a hold, never read again
        var unknown = before.Unknown(after);
        IReadOnlyList<ReadinessHold> holds = unknown.Count == 0
            ? []
            : [new ReadinessHold("TARGET-UNKNOWN", "forge", "recheck once the forge reads the target whole", "unknown: " + string.Join(", ", unknown))];
        var accepted = slot.MoreQueued
            ? Schedule(slot, RecheckOutcome.Accepted)
            : new RecheckStep(slot with { Phase = RecheckPhase.Idle }, RecheckOutcome.Accepted, Next: null, []);
        return accepted with { Holds = holds };
    }

    /// <summary>
    /// Invalidates every outstanding token (a pause or rollback): the generation moves on and nothing is scheduled. The plan
    /// version stays recorded, so a resume starts a read through a Manual delivery, never by replaying the plan event.
    /// </summary>
    /// <param name="slot">The key's slot.</param>
    /// <returns>The idle slot at the next generation.</returns>
    public static RecheckSlot Invalidate(RecheckSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return slot with { Generation = slot.Generation + 1, Phase = RecheckPhase.Idle, MoreQueued = false, Seen = [] };
    }

    private static bool Holds(RecheckSlot slot, RecheckFence fence, RecheckPhase phase)
    {
        ArgumentNullException.ThrowIfNull(fence);
        return fence.Key == slot.Key && fence.Generation == slot.Generation && slot.Phase == phase;
    }

    private static RecheckStep Schedule(RecheckSlot slot, RecheckOutcome outcome)
    {
        var next = slot with { Generation = slot.Generation + 1, Phase = RecheckPhase.Pending, MoreQueued = false };
        return new RecheckStep(next, outcome, new RecheckFence(next.Key, next.Generation), []);
    }
}
