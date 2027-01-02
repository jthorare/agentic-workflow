using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a request stands (P4 plan G3).</summary>
[JsonConverter(typeof(StrictEnumConverter<RequestState>))]
public enum RequestState
{
    /// <summary>Filed; its decision is pending.</summary>
    [JsonStringEnumMemberName("open")]
    Open,

    /// <summary>It was accepted.</summary>
    [JsonStringEnumMemberName("accepted")]
    Accepted,

    /// <summary>It was declined.</summary>
    [JsonStringEnumMemberName("declined")]
    Declined,

    /// <summary>The item was closed before it was decided.</summary>
    [JsonStringEnumMemberName("voided")]
    Voided,
}
