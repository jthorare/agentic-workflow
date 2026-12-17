namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The generation fence for one key (issue 5222, PR 14). Deliveries are deduplicated, one generation is current per key, a
/// delivery that lands while collecting queues exactly one more read, and only the current generation's token may record.
/// Pure: the caller stores the slot and runs the read the step names.
/// </summary>
public static class RecheckFencing
{
    /// <summary>Offers one delivery.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="delivery">The delivery.</param>
    /// <returns>The step.</returns>
    public static RecheckStep Offer(RecheckSlot slot, RecheckDelivery delivery) => throw new NotSupportedException("red: offer");

    /// <summary>Starts collecting for a scheduled read.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="fence">The read's token.</param>
    /// <returns>The step: Collecting, or Stale.</returns>
    public static RecheckStep Begin(RecheckSlot slot, RecheckFence fence) => throw new NotSupportedException("red: begin");

    /// <summary>Ends a read: accepts it when the target held still, drops it and schedules a fresh read when it moved.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <param name="fence">The read's token.</param>
    /// <param name="before">The target before the first page.</param>
    /// <param name="after">The target after the last page.</param>
    /// <returns>The step: Accepted, Discarded or Stale.</returns>
    public static RecheckStep Finish(RecheckSlot slot, RecheckFence fence, TargetSnapshot before, TargetSnapshot after) =>
        throw new NotSupportedException("red: finish");

    /// <summary>Invalidates every outstanding token (a pause or rollback): the generation moves on and nothing is scheduled.</summary>
    /// <param name="slot">The key's slot.</param>
    /// <returns>The idle slot at the next generation.</returns>
    public static RecheckSlot Invalidate(RecheckSlot slot) => throw new NotSupportedException("red: invalidate");
}
