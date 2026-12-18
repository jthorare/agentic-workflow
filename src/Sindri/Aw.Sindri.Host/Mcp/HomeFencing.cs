using System.Text.Json;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Home decision's fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.HomeDecision"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class HomeFencing(JsonSerializerOptions json) : IHomeFencing
{
    public IResult Decision(GetHomeRowResponse row) => McpFencing.JsonResult(row, json, FencePlan.HomeDecision);
}
