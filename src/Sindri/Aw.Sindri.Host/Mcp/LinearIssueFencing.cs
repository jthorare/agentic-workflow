using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Linear issue answers' fencing for a session (<see cref="McpFencing"/> with the Linear plans of <see cref="FencePlan"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class LinearIssueFencing(JsonSerializerOptions json) : ILinearIssueFencing
{
    public IResult List(ListLinearIssuesResponse list) => Fenced(list, FencePlan.LinearIssues);

    public IResult One(GetLinearIssueResponse issue) => Fenced(issue, FencePlan.LinearIssue);

    public IResult Changed(LinearChangeApplied change) => Fenced(change, FencePlan.LinearIssueChanged);

    public IResult Commented(CommentLinearIssueResponse comment) => Fenced(comment, FencePlan.LinearCommentWritten);

    public IResult Created(CreateLinearIssueResponse created) => Fenced(created, FencePlan.LinearIssueCreated, StatusCodes.Status201Created);

    private ContentHttpResult Fenced<T>(T answer, FencePlan plan, int status = StatusCodes.Status200OK)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(answer, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8, status);
    }
}
