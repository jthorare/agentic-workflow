using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Missions;

/// <summary>Who merges a card's pull request.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CardMerge>))]
public enum CardMerge
{
    /// <summary>The owner.</summary>
    [JsonStringEnumMemberName("me")]
    Me,

    /// <summary>Sindri, on its own.</summary>
    [JsonStringEnumMemberName("auto")]
    Auto,
}
