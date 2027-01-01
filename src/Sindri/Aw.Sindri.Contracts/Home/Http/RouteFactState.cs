using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Whether a route still has its evidence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RouteFactState>))]
public enum RouteFactState
{
    /// <summary>The server answered and all sources match.</summary>
    [JsonStringEnumMemberName("proven")]
    Proven,

    /// <summary>A source changed or disappeared since the probe.</summary>
    [JsonStringEnumMemberName("stale")]
    Stale,
}
