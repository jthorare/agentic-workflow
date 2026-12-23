using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Linear issue and triage answers' fencing for a session (<see cref="McpFencing"/> with the Linear plans of <see cref="FencePlan"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class LinearIssueFencing(JsonSerializerOptions json) : ILinearIssueFencing
{
    // the edit's fields that hold text somebody typed in Linear; the others are ids and numbers
    private static readonly string[] _text = [LinearChangeFields.Title, LinearChangeFields.Description];

    private static readonly string[] _projectText = [LinearProjectFields.Name, LinearProjectFields.Description];

    public IResult List(ListLinearIssuesResponse list) => Fenced(list, FencePlan.LinearIssues);

    public IResult One(GetLinearIssueResponse issue) => Fenced(issue, FencePlan.LinearIssue);

    public IResult Triage(GetLinearTriageResponse triage) => Fenced(triage, FencePlan.LinearTriage);

    public IResult Changed(LinearChangeApplied change) => Fenced(change, FencePlan.LinearIssueChanged);

    public (JsonElement Fields, JsonElement Issue) Conflict(LinearChangeConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        return (ConflictFields(conflict.Fields, _text), Apply(conflict.Issue, FencePlan.LinearIssue));
    }

    public IResult Commented(CommentLinearIssueResponse comment) => Fenced(comment, FencePlan.LinearCommentWritten);

    public IResult Created(CreateLinearIssueResponse created, string location)
    {
        ArgumentNullException.ThrowIfNull(created);
        return new CreatedJson(location, Fenced(created, FencePlan.LinearIssueCreated, StatusCodes.Status201Created));
    }

    public IResult Since(LinearSinceResponse since) => Fenced(since, FencePlan.LinearSince);

    public IResult Lookups(LinearLookupsResponse lookups) => Fenced(lookups, FencePlan.LinearLookups);

    public IResult OnCall(SetLinearTriageOnCallResponse onCall) => Fenced(onCall, FencePlan.LinearOnCall);

    public IResult ProjectCreated(CreateLinearProjectResponse created, string location)
    {
        ArgumentNullException.ThrowIfNull(created);
        return new CreatedJson(location, Fenced(created, FencePlan.LinearProjectWritten, StatusCodes.Status201Created));
    }

    public IResult ProjectChanged(LinearProjectChangeApplied change) => Fenced(change, FencePlan.LinearProjectWritten);

    public (JsonElement Fields, JsonElement Project) ProjectConflict(LinearProjectChangeConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        return (ConflictFields(conflict.Fields, _projectText), Apply(conflict.Project, FencePlan.LinearProjectHeld));
    }

    private JsonElement ConflictFields(IReadOnlyList<LinearFieldConflict> conflicts, string[] typed)
    {
        var fields = conflicts.Select(f => typed.Contains(f.Field, StringComparer.Ordinal) ? Apply(f, FencePlan.LinearConflictField) : Plain(f));
        using var list = JsonDocument.Parse("[" + string.Join(',', fields.Select(static f => f.GetRawText())) + "]");
        return list.RootElement.Clone();
    }

    private ContentHttpResult Fenced<T>(T answer, FencePlan plan, int status = StatusCodes.Status200OK) =>
        TypedResults.Text(Apply(answer, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8, status);

    private sealed class CreatedJson(string location, ContentHttpResult inner) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.Location = location;
            return inner.ExecuteAsync(httpContext);
        }
    }

    private JsonElement Apply<T>(T answer, FencePlan plan) => McpFencing.Apply(Plain(answer), plan);

    private JsonElement Plain<T>(T answer)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(answer, json));
        return document.RootElement.Clone();
    }
}
