using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Jobs.Http;

/// <summary>Where a job is (API spec §3.1 'GET /jobs/{jobId}'); written in kebab-case.</summary>
[JsonConverter(typeof(StrictEnumConverter<JobState>))]
public enum JobState
{
    /// <summary>Started and not ended.</summary>
    [JsonStringEnumMemberName("running")]
    Running,

    /// <summary>Ended with 'job.finished', outcome succeeded.</summary>
    [JsonStringEnumMemberName("succeeded")]
    Succeeded,

    /// <summary>Ended with 'job.finished', outcome failed (an error, a throw, or the process stopping while it ran).</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,

    /// <summary>Ended with 'job.cancelled'.</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled,

    /// <summary>Parked on a named signal by 'job.waiting' until 'job.resumed' (for example a setup step that waits for the owner to log in). It holds no job slot, and a restart ends it as failed.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,
}
