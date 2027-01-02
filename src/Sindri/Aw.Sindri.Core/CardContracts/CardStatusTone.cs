using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The colour of a card's status (seam A).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CardStatusTone>))]
public enum CardStatusTone
{
    /// <summary>Nothing to do.</summary>
    [JsonStringEnumMemberName("quiet")]
    Quiet,

    /// <summary>Something runs.</summary>
    [JsonStringEnumMemberName("active")]
    Active,

    /// <summary>It waits for a person.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>It failed.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,

    /// <summary>It is finished and good.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok,
}
