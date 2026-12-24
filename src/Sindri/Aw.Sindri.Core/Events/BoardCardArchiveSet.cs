using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was taken off its board by hand, or put back. The card, its column, links and history stay.</summary>
/// <param name="Card">The card.</param>
/// <param name="Archived">Whether the card is off the board now.</param>
/// <param name="Version">The card's version after the change.</param>
public sealed record BoardCardArchiveSet(BoardCardId Card, bool Archived, long Version)
{
    /// <summary>Why a restore also turned hands-off on, so automatic cleanup doesn't take the card straight back off; null when it didn't.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hold { get; init; }
}
