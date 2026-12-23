using System.Text.Json;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The fence around each read's outside text, with the plan the MCP tool of the same read uses where there is one.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class OutsideTextFencing(JsonSerializerOptions json) : IOutsideTextFencing
{
    public IResult Fenced<T>(T value, OutsideText kind) => McpFencing.JsonResult(value, json, Plan(kind));

    private static FencePlan Plan(OutsideText kind) => kind switch
    {
        OutsideText.NeedsYou => FencePlan.NeedsYou,
        OutsideText.Items => FencePlan.Items,
        OutsideText.Item => FencePlan.Item,
        OutsideText.Timeline => FencePlan.Timeline,
        OutsideText.Queue => FencePlan.Queue,
        OutsideText.WorkflowRuns => FencePlan.WorkflowRuns,
        _ => FencePlan.WorkflowRun,
    };
}
