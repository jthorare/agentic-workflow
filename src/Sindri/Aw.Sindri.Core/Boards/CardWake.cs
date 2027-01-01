using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A message of a card's queue.</summary>
/// <param name="Card">The card.</param>
/// <param name="Request">The request id.</param>
/// <param name="Hash">What "the same request" compares.</param>
/// <param name="Payload">What to send.</param>
/// <param name="State">Where it stands.</param>
public sealed record CardWake(BoardCardId Card, string Request, string Hash, string Payload, CardWakeState State)
{
    /// <summary>How often a send may be refused before the message is left for a person.</summary>
    public const int MaxTries = 5;

    /// <summary>The event the message is about, one message per card and key; null for a message of no event.</summary>
    public string? EventKey { get; init; }

    /// <summary>How often the agent's terminal refused it.</summary>
    public int Tries { get; init; }

    /// <summary>Whether it was refused too often: it is not sent any more, and stays for a person with its text.</summary>
    public bool Failed => State == CardWakeState.Waiting && Tries >= MaxTries;

    /// <summary>Whether Sindri typed it and did not press Enter: it stands in the agent's input box, is never typed again and holds nothing back.</summary>
    public bool NotEntered { get; init; }

    /// <summary>Where it came from: 'owner', 'phone' or the caller's id.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>Who sent it.</summary>
    public string Actor { get; init; } = string.Empty;

    /// <summary>When it was kept; null for a row from before the time was written.</summary>
    public DateTimeOffset? At { get; init; }

    /// <summary>When its first key was about to be typed; null when it was not typed, or before the time was written.</summary>
    public DateTimeOffset? Typed { get; init; }

    /// <summary>The launch it was last sent to, or null.</summary>
    public string? Launch { get; init; }
}
