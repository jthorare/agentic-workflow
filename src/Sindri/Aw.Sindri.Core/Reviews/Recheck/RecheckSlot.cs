using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The fence state of one key, kept durable by the caller so a restarted worker resumes from it. Generations only grow; an
/// invalidated or finished generation's token is stale.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Generation">The current generation (0 before the first read).</param>
/// <param name="Phase">Where the current generation stands.</param>
/// <param name="MoreQueued">Whether a delivery landed while collecting, so one more read follows.</param>
/// <param name="Seen">The delivery ids already folded into the current or queued read.</param>
/// <param name="CardVersion">The newest plan card version started or accepted, or null.</param>
public sealed record RecheckSlot(RecheckKey Key, long Generation, RecheckPhase Phase, bool MoreQueued, IReadOnlyList<RecheckDeliveryId> Seen, long? CardVersion)
{
    /// <summary>A key nobody has read yet.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The idle slot at generation 0.</returns>
    public static RecheckSlot Empty(RecheckKey key) => new(key, 0, RecheckPhase.Idle, MoreQueued: false, [], CardVersion: null);

    /// <summary>Whether <paramref name="other"/> holds the same state, field by field (the delivery ids in order).</summary>
    /// <param name="other">The other slot.</param>
    /// <returns>True when every field matches.</returns>
    public bool Matches(RecheckSlot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Key == other.Key && Generation == other.Generation && Phase == other.Phase && MoreQueued == other.MoreQueued
            && CardVersion == other.CardVersion && Seen.SequenceEqual(other.Seen);
    }
}
