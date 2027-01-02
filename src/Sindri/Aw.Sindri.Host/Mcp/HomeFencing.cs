using System.Text.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetDigest;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Features.ListHome;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Home decision and daily digest fencing: the whole answer through <see cref="McpFencing"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class HomeFencing(JsonSerializerOptions json) : IHomeFencing
{
    public IResult Rows(ListHomeResponse page) => McpFencing.JsonResult(page, json, FencePlan.HomeRows);

    public IResult Decision(GetHomeRowResponse row) => McpFencing.JsonResult(row, json, FencePlan.HomeDecision);

    public IResult Digest(GetDigestResponse digest) => McpFencing.JsonResult(digest, json, FencePlan.Digest);
}
