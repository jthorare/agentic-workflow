using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The workflow run routes for a session: text an agent or a stranger may have written is fenced (an outcome, an answer's note, the title of the card a run is about).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class RunFencing(JsonSerializerOptions json) : IRunFencing
{
    /// <summary>What GET /sindri/workflow-runs/{run} fences.</summary>
    internal static FencePlan RunPlan { get; } = new("sindri:workflow-run", [new("subject"), new("outcome.text"), new("nodes[].output.note")]);

    /// <summary>What GET /sindri/workflows/{slug}/runs fences.</summary>
    internal static FencePlan ListPlan { get; } = new("sindri:workflow-run", [new("runs[].subject")]);

    public IResult Run(GetWorkflowRunResponse run) => Fenced(AwJson.Serialize(run, json), RunPlan);

    public IResult Runs(ListWorkflowRunsResponse runs) => Fenced(AwJson.Serialize(runs, json), ListPlan);

    private static IResult Fenced(string body, FencePlan plan)
    {
        using var document = JsonDocument.Parse(body);
        return TypedResults.Text(McpFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
