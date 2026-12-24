using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>The durable fence slot per key, so a restarted worker resumes from it.</summary>
public interface IRecheckSlots
{
    /// <summary>The key's slot, or <see cref="RecheckSlot.Empty"/> when none is stored.</summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The slot.</returns>
    public ValueTask<Result<RecheckSlot>> Read(RecheckKey key, CancellationToken cancellationToken);

    /// <summary>Replaces the slot only when the stored one still equals <paramref name="expected"/>.</summary>
    /// <param name="expected">The slot the caller read.</param>
    /// <param name="next">The slot to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when stored, false when another writer changed it first.</returns>
    public ValueTask<Result<bool>> Replace(RecheckSlot expected, RecheckSlot next, CancellationToken cancellationToken);
}
