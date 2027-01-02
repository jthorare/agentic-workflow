using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a run of a workshop file is.</summary>
[JsonConverter(typeof(StrictEnumConverter<WorkshopRunState>))]
public enum WorkshopRunState
{
    /// <summary>Its steps are starting, one after the other.</summary>
    [JsonStringEnumMemberName("starting")]
    Starting,

    /// <summary>Every server answers.</summary>
    [JsonStringEnumMemberName("ready")]
    Ready,

    /// <summary>What it started is being ended.</summary>
    [JsonStringEnumMemberName("stopping")]
    Stopping,

    /// <summary>Sindri couldn't end everything it started. It can be stopped again.</summary>
    [JsonStringEnumMemberName("still-running")]
    StillRunning,

    /// <summary>Someone stopped it, or Sindri stopped.</summary>
    [JsonStringEnumMemberName("stopped")]
    Stopped,

    /// <summary>A server ended by itself, so the rest was ended too; or Sindri itself ended while the app ran.</summary>
    [JsonStringEnumMemberName("stopped-by-a-crash")]
    Crashed,

    /// <summary>A step didn't get done or ready, so the rest was ended too.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
