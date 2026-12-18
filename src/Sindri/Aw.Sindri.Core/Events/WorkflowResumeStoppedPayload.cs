using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>
/// The 'workflow.resume.stopped' payload (issue 5252): terminal settlement recorded when a persisted resume intent could not deliver because a guard tripped (changed branch, expired question, paused card, or replaced/ended workflow) while prior evidence stays untouched.
/// </summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The 'ask_owner' node.</param>
/// <param name="QuestionSequence">The question version the stopped intent targeted.</param>
/// <param name="Code">The catalogue error code (SND-GRAPH-14x / SND-GRAPH-107).</param>
/// <param name="Reason">One actionable reason explaining why the resume stopped.</param>
/// <param name="By">The actor who recorded the intent.</param>
public sealed record WorkflowResumeStoppedPayload(
    WorkflowRunId Run,
    NodeId Node,
    long QuestionSequence,
    string Code,
    string Reason,
    string By)
{
    /// <summary>The item inside a 'for_each' body, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Item { get; init; }
}
