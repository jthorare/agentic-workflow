using System.Globalization;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>Where a card stands in the queue for a free agent slot.</summary>
/// <param name="Place">Its place, from 1.</param>
/// <param name="Of">How many cards wait for the same limit.</param>
/// <param name="Since">Since when it waits.</param>
internal sealed record AgentWipPlace(int Place, int Of, DateTimeOffset Since)
{
    /// <summary>What the computer is short of, when that holds the card.</summary>
    internal string? Reason { get; init; }

    /// <summary>The card's status line.</summary>
    internal string Line => string.Create(CultureInfo.InvariantCulture, $"{Reason ?? "Queued"} (slot {Place} of {Of})");
}
