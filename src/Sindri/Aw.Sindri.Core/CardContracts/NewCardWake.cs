using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>A message to keep for a card.</summary>
/// <param name="Card">The card.</param>
/// <param name="Request">The request id.</param>
/// <param name="Hash">What "the same request" compares.</param>
/// <param name="Payload">What to send, redacted.</param>
/// <param name="Source">Who the wake says it is from, as seam 1 names it.</param>
/// <param name="EventKey">One message per card and key, or null.</param>
public sealed record NewCardWake(BoardCardId Card, string Request, string Hash, string Payload, string Source, string? EventKey = null)
{
    /// <summary>Who sends it, for the card's history.</summary>
    public string Actor { get; init; } = string.Empty;

    /// <summary>The launch a person wrote it for, or null: a person's message is typed only into this launch or one that continues its conversation.</summary>
    public string? Launch { get; init; }

    /// <summary>The agent a person chose with this message (issue 6916), or null. Not stored: the card keeps it.</summary>
    public string? Agent { get; init; }

    /// <summary>The model a person chose with this message (issue 5696), or null. Not stored.</summary>
    public string? Model { get; init; }

    /// <summary>The effort a person chose with this message (issue 5696), or null. Not stored.</summary>
    public string? Effort { get; init; }

    /// <summary>The repo a person named for a card that has none, for its first agent. Not stored.</summary>
    public string? Repo { get; init; }

    /// <summary>Whether the caller may start a card's first agent: the owner, the paired phone or an agent session. Not stored.</summary>
    public bool MayStart { get; init; }
}
