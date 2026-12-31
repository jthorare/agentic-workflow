using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetStepMessage;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Host.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The workflow run reads for a session, fenced by the plans the <c language="text">workflow_run_get</c> and <c language="text">workflow_runs</c> tools use, so the two reads can't drift apart.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class RunFencing(JsonSerializerOptions json) : IRunFencing
{
    public IResult Run(GetWorkflowRunResponse run) => Fenced(AwJson.Serialize(run, json), FencePlan.WorkflowRun);

    public IResult Message(GetStepMessageResponse message) => Fenced(AwJson.Serialize(message, json), FencePlan.StepMessage);

    public IResult Runs(ListWorkflowRunsResponse runs) => Fenced(AwJson.Serialize(runs, json), FencePlan.WorkflowRuns);

    private static ContentHttpResult Fenced(byte[] body, FencePlan plan)
    {
        using var document = JsonDocument.Parse(body);
        return TypedResults.Text(JsonFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
