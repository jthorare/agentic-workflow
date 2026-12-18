using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Linear issue and triage routes' fencing for a session (<see cref="McpFencing"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class LinearIssueFencing(JsonSerializerOptions json) : ILinearIssueFencing
{
    public IResult List(ListLinearIssuesResponse list) => Fence(list, FencePlan.LinearIssues);

    public IResult One(GetLinearIssueResponse issue) => Fence(issue, FencePlan.LinearIssue);

    public IResult Triage(GetLinearTriageResponse triage) => Fence(triage, FencePlan.LinearTriage);

    private ContentHttpResult Fence<T>(T value, FencePlan plan)
        where T : class
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(value, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
