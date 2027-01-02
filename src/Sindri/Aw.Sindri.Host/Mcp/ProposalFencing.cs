using System.Text.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The proposal answers' fencing (<see cref="McpFencing"/> with <see cref="FencePlan.Proposals"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class ProposalFencing(JsonSerializerOptions json) : IProposalFencing
{
    public IResult Fenced<T>(T answer) => McpFencing.JsonResult(answer, json, FencePlan.Proposals);
}
