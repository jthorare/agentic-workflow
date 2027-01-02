using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>How a launched session ended (API spec §8.1).</summary>
[JsonConverter(typeof(StrictEnumConverter<SessionEndReason>))]
public enum SessionEndReason
{
    /// <summary>'session wrap' reported the agent's exit.</summary>
    [JsonStringEnumMemberName("exit")]
    Exit,

    /// <summary>No heartbeat for 120 s.</summary>
    [JsonStringEnumMemberName("lost")]
    Lost,

    /// <summary>The agent's turn ended with no report, and nothing happened for ‘Launches.LaunchRules.IdleAfter’.</summary>
    [JsonStringEnumMemberName("idle")]
    Idle,

    /// <summary>A sandbox limit killed the session (memory or wall); 'session.ended' names the kind, the limit and the peak. The engine maps it to step.failed(limit).</summary>
    [JsonStringEnumMemberName("limit")]
    Limit,

    /// <summary>Sindri ended the session because it was stopping. The session didn't fail; its branch and result file are kept.</summary>
    [JsonStringEnumMemberName("interrupted")]
    Interrupted,
}
