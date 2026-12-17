using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Home decision's fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.HomeDecision"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class HomeFencing(JsonSerializerOptions json) : IHomeFencing
{
    public IResult Decision(GetHomeRowResponse row)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(row, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.HomeDecision).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
