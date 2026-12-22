using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The scratch store of one scan of the ledger (issue 5730): the lookups that join events, and the events found, in sequence order. It lives outside memory because
/// a link can stay needed across any number of runs. A write that fails (the size cap, the disk) sets <see cref="Failure"/> and every later write does nothing, so
/// the scan stops after its page and offers nothing.
/// </summary>
public interface IMateScanIndex : IDisposable
{
    /// <summary>Gets the first write or read that failed, or null.</summary>
    public Error? Failure { get; }

    /// <summary>Sets a lookup; a key that exists keeps its place in the order.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    public void Set(MateScanSlot slot, string key, string value);

    /// <summary>The value of a key.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="key">The key.</param>
    /// <returns>The value, or null.</returns>
    public string? Get(MateScanSlot slot, string key);

    /// <summary>The value of the oldest key that starts with <paramref name="prefix"/>.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="prefix">The start of the key.</param>
    /// <returns>The value, or null.</returns>
    public string? FirstWithPrefix(MateScanSlot slot, string prefix);

    /// <summary>The oldest key that holds <paramref name="value"/>.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="value">The value.</param>
    /// <returns>The key, or null.</returns>
    public string? KeyOf(MateScanSlot slot, string value);

    /// <summary>Removes a key.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="key">The key.</param>
    public void Remove(MateScanSlot slot, string key);

    /// <summary>Removes every key that holds <paramref name="value"/>.</summary>
    /// <param name="slot">The lookup.</param>
    /// <param name="value">The value.</param>
    public void RemoveValue(MateScanSlot slot, string value);

    /// <summary>How many keys a lookup holds.</summary>
    /// <param name="slot">The lookup.</param>
    /// <returns>The count.</returns>
    public long Count(MateScanSlot slot);

    /// <summary>Keeps one found event.</summary>
    /// <param name="found">The event.</param>
    /// <param name="closedBy">What takes it back before delivery (an answer, a decision), or null.</param>
    /// <param name="closedWith">A wider thing that takes it back (its run, its item), or null.</param>
    public void Offer(MateEvent found, string? closedBy = null, string? closedWith = null);

    /// <summary>Takes back every found event that <paramref name="key"/> closes.</summary>
    /// <param name="key">What ended.</param>
    public void Withdraw(string key);

    /// <summary>The found events after <paramref name="after"/>, oldest first.</summary>
    /// <param name="after">The sequence to start after.</param>
    /// <param name="max">The most to return.</param>
    /// <returns>The events, or the failure.</returns>
    public Result<IReadOnlyList<MateEvent>> Read(long after, int max);
}
