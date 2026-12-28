using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Missions;

/// <summary>Who merges a card's pull request.</summary>
[JsonConverter(typeof(StrictEnumConverter<CardMerge>))]
public enum CardMerge
{
    /// <summary>The owner.</summary>
    [JsonStringEnumMemberName("me")]
    Me,

    /// <summary>Sindri, on its own.</summary>
    [JsonStringEnumMemberName("auto")]
    Auto,
}
