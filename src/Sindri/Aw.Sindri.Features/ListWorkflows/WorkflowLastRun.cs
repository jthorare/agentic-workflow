using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.ListWorkflows;

/// <summary>A workflow's newest run in the list row.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="At">When the run was recorded.</param>
internal sealed record WorkflowLastRun(WorkflowRunId Run, string Status, DateTimeOffset At)
{
    /// <summary>'stopped', 'nothing' or 'other' for a succeeded run that says the work was not done, else absent. Never the run's own sentence.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Outcome { get; init; }
}
