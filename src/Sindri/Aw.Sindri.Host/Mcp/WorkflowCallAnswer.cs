using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Host.Mcp;

/// <summary>What workflow_call answers.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">'succeeded', 'failed', 'asks' or 'running'.</param>
/// <param name="Result">The run's result when it succeeded.</param>
/// <param name="Error">Why it failed, or why the result can't be read.</param>
internal sealed record WorkflowCallAnswer(
    WorkflowRunId Run,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] JsonNode? Result,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error)
{
    /// <summary>The open questions, when the run asks.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorkflowCallAsk? Asks { get; init; }

    /// <summary>How a run that succeeded says it ended, when it says the work was not done (issue 6358).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RunOutcome? Outcome { get; init; }
}
