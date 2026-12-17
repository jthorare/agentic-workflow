using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Home;

/// <summary>Whether Home's picture of one source can be trusted (issue 5250; home spec §5.5, §7.3).</summary>
[JsonConverter(typeof(StrictEnumConverter<HomeSourceState>))]
public enum HomeSourceState
{
    /// <summary>Read within the last five minutes.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok,

    /// <summary>The last good read is older than five minutes; its rows may be out of date.</summary>
    [JsonStringEnumMemberName("stale")]
    Stale,

    /// <summary>The last read failed, or the source was never read since Sindri started; its rows are kept as they were.</summary>
    [JsonStringEnumMemberName("unavailable")]
    Unavailable,

    /// <summary>The source is not set up on this box (no aw-meta, or no aw-meta team), so there is nothing to read; rows it raised before are kept as they were.</summary>
    [JsonStringEnumMemberName("not-set-up")]
    NotSetUp,
}
