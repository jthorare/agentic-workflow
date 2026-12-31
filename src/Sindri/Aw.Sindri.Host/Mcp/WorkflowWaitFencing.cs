using System.Text.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The wait route's fencing for a session (<see cref="McpFencing"/> with <see cref="FencePlan.WorkflowWait"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class WorkflowWaitFencing(JsonSerializerOptions json) : IWorkflowWaitFencing
{
    public IResult Answer(WaitForWorkflowRunResponse answer) => McpFencing.JsonResult(answer, json, FencePlan.WorkflowWait);
}
