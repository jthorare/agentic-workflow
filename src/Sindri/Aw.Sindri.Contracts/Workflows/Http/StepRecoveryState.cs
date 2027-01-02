using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>Where a step's recovery is (teams seam 4). The node's status stays 'running' in the first three; the last two are Needs you rows, and only the last is red.</summary>
[JsonConverter(typeof(StrictEnumConverter<StepRecoveryState>))]
public enum StepRecoveryState
{
    /// <summary>"Reconnecting to the agent".</summary>
    [JsonStringEnumMemberName("reconnecting")]
    Reconnecting,

    /// <summary>"Continuing where it stopped", or with a new conversation "Continuing with a new agent. The old conversation could not be opened."</summary>
    [JsonStringEnumMemberName("continuing")]
    Continuing,

    /// <summary>"Waiting for your answer. The agent starts again when you answer."</summary>
    [JsonStringEnumMemberName("waiting-owner")]
    WaitingOwner,

    /// <summary>"Sindri stopped in the middle of this step. Did it happen?"</summary>
    [JsonStringEnumMemberName("needs-check")]
    NeedsCheck,

    /// <summary>"Tried twice. Needs you."</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
