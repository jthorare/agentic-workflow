using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>Where one step of a run is.</summary>
[JsonConverter(typeof(StrictEnumConverter<WorkshopStepState>))]
public enum WorkshopStepState
{
    /// <summary>An earlier step isn't done or ready yet.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>It runs, and is not done or ready yet.</summary>
    [JsonStringEnumMemberName("running")]
    Running,

    /// <summary>The server's path answers.</summary>
    [JsonStringEnumMemberName("ready")]
    Ready,

    /// <summary>The command ended with 0.</summary>
    [JsonStringEnumMemberName("done")]
    Done,

    /// <summary>It was ended with the run.</summary>
    [JsonStringEnumMemberName("stopped")]
    Stopped,

    /// <summary>It is why the run ended.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
