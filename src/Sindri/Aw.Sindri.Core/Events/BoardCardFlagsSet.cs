using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card's flags changed.</summary>
/// <param name="Card">The card.</param>
/// <param name="HandsOff">Whether the card is out of automation.</param>
/// <param name="Version">The card's version after the change.</param>
public sealed record BoardCardFlagsSet(BoardCardId Card, bool HandsOff, long Version)
{
    /// <summary>Why the flag was set, when the writer gave a reason (a card added for a closed issue); null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }
}
