using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Events;

/// <summary>What allowed a merge (seam B of the work team).</summary>
[JsonConverter(typeof(StrictEnumConverter<MergeAllowance>))]
public enum MergeAllowance
{
    /// <summary>The owner's press on Merge.</summary>
    [JsonStringEnumMemberName("press")]
    Press,

    /// <summary>The owner's drag to Done.</summary>
    [JsonStringEnumMemberName("drag")]
    Drag,

    /// <summary>A permission given before.</summary>
    [JsonStringEnumMemberName("permission")]
    Permission,

    /// <summary>The board lets a workflow merge what is proven and reviewed.</summary>
    [JsonStringEnumMemberName("workflowProven")]
    WorkflowProven,

    /// <summary>The owner's answer to a workflow's question.</summary>
    [JsonStringEnumMemberName("workflowApproved")]
    WorkflowApproved,
}
