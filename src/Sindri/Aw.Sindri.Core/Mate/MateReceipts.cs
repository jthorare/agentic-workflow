using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The receipts of the newest messages to the Mate. Past <see cref="Most"/> the oldest go, and <see cref="Floor"/> keeps the youngest id that went:
/// an id at or below it may have been typed, so it is never typed again.
/// </summary>
/// <param name="Kept">The receipts, oldest id first.</param>
/// <param name="Floor">The youngest id whose receipt is gone; null while none is.</param>
public sealed record MateReceipts(IReadOnlyList<MateReceipt> Kept, MateMessageId? Floor)
{
    /// <summary>The most receipts kept.</summary>
    public const int Most = 500;

    /// <summary>No receipts yet.</summary>
    public static MateReceipts None { get; } = new([], Floor: null);

    /// <summary>The receipt of a message.</summary>
    /// <param name="message">The id.</param>
    /// <returns>The receipt, or null.</returns>
    public MateReceipt? Find(MateMessageId message) => Kept.FirstOrDefault(r => r.Message == message);

    /// <summary>Whether a message without a receipt may be one whose receipt is gone.</summary>
    /// <param name="message">The id.</param>
    /// <returns>True when it must not be typed.</returns>
    public bool IsTooOld(MateMessageId message) => Floor is { } floor && string.CompareOrdinal(message.Value, floor.Value) <= 0;

    /// <summary>Adds a receipt, or replaces the one with its id.</summary>
    /// <param name="receipt">The receipt.</param>
    /// <returns>The receipts, at most <see cref="Most"/>.</returns>
    public MateReceipts With(MateReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        List<MateReceipt> all = [.. Kept.Where(r => r.Message != receipt.Message).Append(receipt).OrderBy(static r => r.Message.Value, StringComparer.Ordinal)];
        var gone = all.Count - Most;
        if (gone <= 0)
        {
            return this with { Kept = all };
        }

        var youngest = all[gone - 1].Message;
        return new MateReceipts(all[gone..], IsTooOld(youngest) ? Floor : youngest);
    }
}
