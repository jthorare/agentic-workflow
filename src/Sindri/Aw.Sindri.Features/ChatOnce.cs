using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features;

/// <summary>
/// Types a message at most once (issue 5668): the receipt is saved before the first key, so a repeat of the id never types again, also after Sindri stopped in
/// between: it answers what is known, and "uncertain" when nothing is. The caller lets one message through at a time.
/// </summary>
internal static class ChatOnce
{
    /// <summary>The word for a message that stands in the box without Enter. No caller reads it: the Mate's chat answers with a sentence.</summary>
    internal const string NotEntered = "not-entered";

    /// <summary>What is known of an id before anything is typed.</summary>
    /// <param name="Before">The receipts as they are.</param>
    /// <param name="Fresh">The receipt this message would get.</param>
    /// <param name="Answer">The word of the earlier send, when the same message came before.</param>
    internal sealed record Known(MateReceipts Before, MateReceipt Fresh, string? Answer)
    {
        /// <summary>True when the id was used for something else.</summary>
        public bool Reused { get; init; }

        /// <summary>True when the id is older than every one remembered.</summary>
        public bool TooOld { get; init; }
    }

    /// <summary>Looks the id up.</summary>
    /// <param name="receipts">The receipts.</param>
    /// <param name="message">The id.</param>
    /// <param name="fingerprinted">What the id stands for: the text, and what else makes it another message.</param>
    /// <returns>What is known, or why the receipts can't be read.</returns>
    internal static Result<Known> Look(IMateReceiptStore receipts, MateMessageId message, string fingerprinted)
    {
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
    internal static async ValueTask<Result<MateSend>> Type(IMateReceiptStore receipts, Known known, Func<ValueTask<MateSend>> type)
    {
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
    internal static bool TypedNothing(MateSend send) => send is MateSend.Refused or MateSend.Asking or MateSend.Starting or MateSend.Unreadable or MateSend.Draft or MateSend.NoLetters;

    /// <summary>The word of an outcome.</summary>
    /// <param name="outcome">The outcome; null while it is typed.</param>
    /// <returns>'delivered', 'sent', 'uncertain' or <see cref="NotEntered"/>.</returns>
    internal static string Word(MateSend? outcome)
    {
        return outcome switch
        {
            MateSend.Delivered => "delivered",
            MateSend.Sent => "sent",
            MateSend.NotEntered => NotEntered,
            null or MateSend.Uncertain or MateSend.Refused or MateSend.Asking or MateSend.Starting or MateSend.Draft or MateSend.NoLetters or MateSend.Unreadable => "uncertain",
            _ => "uncertain",
        };
    }
}
