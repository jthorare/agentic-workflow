using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>GET /sindri/workflow-runs/{run} for a session: the answer fenced by <see cref="FencePlan.WorkflowRun"/>, the same plan the <c language="text">workflow_run_get</c> tool uses, so the two reads can't drift apart.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class RunFencing(JsonSerializerOptions json) : IRunFencing
{
    public IResult Run(GetWorkflowRunResponse run)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(run, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.WorkflowRun).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
