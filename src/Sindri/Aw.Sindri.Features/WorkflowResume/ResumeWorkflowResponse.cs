using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>The waiting workflow resumed once from the owner's answer (issue 5252).</summary>
/// <param name="Run">The original waiting run.</param>
/// <param name="Node">The 'ask_owner' node.</param>
/// <param name="QuestionSequence">The ledger sequence of the question that was answered.</param>
/// <param name="Answer">The answer handed to the workflow.</param>
/// <param name="AnsweredBy">The owner actor that answered.</param>
/// <param name="Status">Always "resumed" on a 200 response.</param>
/// <param name="IntentSequence">The ledger sequence of the durable 'workflow.resume.requested' claim.</param>
internal sealed record ResumeWorkflowResponse(
    WorkflowRunId Run,
    NodeId Node,
    long QuestionSequence,
    string Answer,
    string AnsweredBy,
    string Status,
    long IntentSequence)
{
    /// <summary>The 1-based item inside a 'for_each' loop, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Item { get; init; }
}
