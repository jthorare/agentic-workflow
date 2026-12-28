using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// Types a message at most once (issue 5668): the receipt is saved before the first key, so a repeat of the id never types again, also after Sindri stopped in
/// between: it answers what is known, and "uncertain" when nothing is. The caller lets one message through at a time.
/// </summary>
public static class ChatOnce
{
    /// <summary>What is known of an id before anything is typed.</summary>
    public sealed class Known
    {
        internal Known(MateReceipts before, MateReceipt fresh, string? answer) => (Before, Fresh, Answer) = (before, fresh, answer);

        /// <summary>The receipts as they are.</summary>
        public MateReceipts Before { get; }

        /// <summary>The receipt this message would get.</summary>
        public MateReceipt Fresh { get; }

        /// <summary>The word of the earlier send, when the same message came before.</summary>
        public string? Answer { get; }

        /// <summary>True when the id was used for something else.</summary>
        public bool Reused { get; internal init; }

        /// <summary>True when the id is older than every one remembered.</summary>
        public bool TooOld { get; internal init; }
    }

    /// <summary>Looks the id up.</summary>
    /// <param name="receipts">The receipts.</param>
    /// <param name="message">The id.</param>
    /// <param name="fingerprinted">What the id stands for: the text, and what else makes it another message.</param>
    /// <returns>What is known, or why the receipts can't be read.</returns>
    public static Result<Known> Look(IMateReceiptStore receipts, MateMessageId message, string fingerprinted)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        var loaded = receipts.Load();
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var fresh = new MateReceipt(message, MateReceipt.FingerprintOf(message, fingerprinted), Outcome: null);
        if (loaded.Value.Find(message) is not { } earlier)
        {
            return new Known(loaded.Value, fresh, Answer: null) { TooOld = loaded.Value.IsTooOld(message) };
        }

        var same = string.Equals(earlier.Fingerprint, fresh.Fingerprint, StringComparison.Ordinal);
        return new Known(loaded.Value, fresh, same ? Word(earlier.Outcome) : null) { Reused = !same };
    }

    /// <summary>Saves the receipt, types, and saves what became of it.</summary>
    /// <param name="receipts">The receipts.</param>
    /// <param name="known">What <see cref="Look"/> said of an id that has no receipt.</param>
    /// <param name="type">Types the line.</param>
    /// <returns>What became of it, or why the receipt couldn't be saved, and then nothing was typed.</returns>
    public static async ValueTask<Result<MateSend>> Type(IMateReceiptStore receipts, Known known, Func<ValueTask<MateSend>> type)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(type);
        var open = known.Before.With(known.Fresh);
        var saved = receipts.Save(open);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var send = await type().ConfigureAwait(false);

        // why: when nothing was typed the id stays free; when this save fails, a repeat is "uncertain", never a second time typed
        _ = receipts.Save(TypedNothing(send) ? known.Before : open.With(known.Fresh with { Outcome = send }));
        return send;
    }

    /// <summary>Whether the outcome means that nothing was typed.</summary>
    /// <param name="send">The outcome.</param>
    /// <returns>True when so.</returns>
    public static bool TypedNothing(MateSend send) => send is MateSend.Refused or MateSend.Asking or MateSend.Starting or MateSend.Unreadable or MateSend.Draft or MateSend.NoLetters;

    /// <summary>The word of an outcome.</summary>
    /// <param name="outcome">The outcome; null while it is typed.</param>
    /// <returns>'delivered', 'sent' or 'uncertain'.</returns>
    public static string Word(MateSend? outcome)
    {
        var typed = outcome == MateSend.Sent ? "sent" : "uncertain";
        return outcome == MateSend.Delivered ? "delivered" : typed;
    }
}
