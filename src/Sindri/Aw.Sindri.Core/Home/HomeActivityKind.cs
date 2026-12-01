using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Home;

/// <summary>What a collector saw on a source since a row was marked done (home spec §5.4).</summary>
[JsonConverter(typeof(StrictEnumConverter<HomeActivityKind>))]
public enum HomeActivityKind
{
    /// <summary>Nothing that can bring a done row back.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>An agent session asked again.</summary>
    [JsonStringEnumMemberName("session-asking")]
    SessionAsking,

    /// <summary>CI went red on the owner's own PR.</summary>
    [JsonStringEnumMemberName("ci-red")]
    CiRed,

    /// <summary>A PR got a new head commit.</summary>
    [JsonStringEnumMemberName("new-head")]
    NewHead,

    /// <summary>A review was requested from the owner.</summary>
    [JsonStringEnumMemberName("review-requested")]
    ReviewRequested,
}
