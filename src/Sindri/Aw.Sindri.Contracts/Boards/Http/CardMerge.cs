using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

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
