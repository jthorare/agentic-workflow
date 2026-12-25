using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>GET /sindri/workflow-runs/{run} for a session: the answer with <c language="text">outcome.text</c> and an answer's <c language="text">note</c> fenced, because an agent may have written them.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class RunFencing(JsonSerializerOptions json) : IRunFencing
{
    private static readonly FencePlan _outcome = new("sindri:workflow-run", [new("outcome.text"), new("nodes[].output.note")]);

    public IResult Run(GetWorkflowRunResponse run)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(run, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, _outcome).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
