using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>Whether a card's Mate may do something.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CardMateVerdict>))]
public enum CardMateVerdict
{
    /// <summary>It does it by itself.</summary>
    [JsonStringEnumMemberName("alone")]
    Alone,

    /// <summary>It asks the owner first.</summary>
    [JsonStringEnumMemberName("asks")]
    Asks,

    /// <summary>It may not.</summary>
    [JsonStringEnumMemberName("never")]
    Never,
}
