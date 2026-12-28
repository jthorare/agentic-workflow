using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Failures;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>One execution of one node.</summary>
/// <param name="Node">The node.</param>
/// <param name="ItemIndex">The item's position, 0 for a node that runs once.</param>
/// <param name="Status">'running', 'waiting', 'succeeded', 'failed', 'skipped' or 'cancelled'.</param>
/// <param name="Input">The interpolated config the block got, or null.</param>
/// <param name="Output">What the block produced, or null.</param>
/// <param name="Truncated">True when Sindri cut the output to fit its size limit; a cut input never sets it (#3896).</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="Agent">Null unless the row is a 'run_agent' node the run waits on; then 'waiting' (a takeover applies) or 'taken_over' (a handback applies).</param>
/// <param name="Raw">The scrubbed model text of a failed prompt step, cut at 64 KB, or null (P3e, spec §6.2).</param>
/// <param name="Failure">A failed row's §6.1 sentence and fix, the step named by its title (#3304, spec §7.3); left out when the row did not fail or its code has no sentence.</param>
internal sealed record NodeRunView(NodeId Node, int ItemIndex, string Status, JsonNode? Input, JsonNode? Output, bool Truncated, string? Error, string? Agent = null, string? Raw = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StepFailure? Failure = null)
{
    /// <summary>How long the node ran in seconds; null while it has not ended or when the row has no times. Issue 3683.</summary>
    public double? Seconds { get; init; }

    /// <summary>When the step began, on a step that has not ended; left out otherwise (issue 6293).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>How long a step that has not ended has run so far, in seconds; left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RunningSeconds { get; init; }

    /// <summary>What the agent of a running 'run_agent' step is doing; left out when its session says nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AgentActivity? Activity { get; init; }

    /// <summary>True when a re-run copied this row from its source run instead of running the step again (#4785); left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Restored { get; init; }

    /// <summary>The question this step waits on the owner for; left out when it asks none (issue 5813).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StepQuestion? Question { get; init; }

    /// <summary>How Sindri is bringing the step back after it lost its session (teams seam 4); left out when there is no recovery.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StepRecovery? Recovery { get; init; }
}
