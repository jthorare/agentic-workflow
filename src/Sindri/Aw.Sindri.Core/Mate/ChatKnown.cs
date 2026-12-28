namespace Aw.Sindri.Core.Mate;

/// <summary>What is known of a message's id before anything is typed: see <see cref="ChatOnce"/>.</summary>
public sealed class ChatKnown
{
    internal ChatKnown(MateReceipts before, MateReceipt fresh, string? answer)
    {
        Before = before;
        Fresh = fresh;
        Answer = answer;
    }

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
