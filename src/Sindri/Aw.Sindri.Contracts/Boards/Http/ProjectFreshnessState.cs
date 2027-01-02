using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A source's state on the freshness line.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProjectFreshnessState>))]
public enum ProjectFreshnessState
{
    /// <summary>Synced and clean.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok,

    /// <summary>Hasn't finished its first read.</summary>
    [JsonStringEnumMemberName("syncing")]
    Syncing,

    /// <summary>Its last run failed, or it can't run (a missing token).</summary>
    [JsonStringEnumMemberName("failing")]
    Failing,
}
