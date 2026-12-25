using System.Text.Json;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.LinearConnection;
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

    private static readonly string[] _issueFences = [FencePlan.LinearIssue.Source];

    // why: a project's name and description are read fenced under either source
    private static readonly string[] _projectFences = [FencePlan.LinearIssue.Source, FencePlan.LinearProjects.Source];

    public IResult List(ListLinearIssuesResponse list) => Fenced(list, FencePlan.LinearIssues);

    public IResult One(GetLinearIssueResponse issue) => Fenced(issue, FencePlan.LinearIssue);

    public Result<ChangeLinearIssueBody> Sent(ChangeLinearIssueBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (Refusal(body.Set, _text, _issueFences) is { } refused)
        {
            return refused;
        }

        return body.Opened is { } opened ? body with { Opened = opened.ToDictionary(static f => f.Key, static f => Unfenced(f.Value), StringComparer.Ordinal) } : body;
    }

    public IResult Project(LinearProjectWriteView project) => Fenced(project, FencePlan.LinearProject);

    public Result<ChangeLinearProjectBody> Sent(ChangeLinearProjectBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return Refusal(body.Set, _projectText, _projectFences) is { } refused ? refused : body;
    }

    public Result<CreateLinearProjectRequest> Sent(CreateLinearProjectRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Holds(request.Name, _projectFences))
        {
            return FenceRefused(LinearProjectFields.Name);
        }

        return Holds(request.Description, _projectFences) ? FenceRefused(LinearProjectFields.Description) : request;
    }

    public Result<PostLinearProjectUpdateBody> Sent(PostLinearProjectUpdateBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return Holds(body.Body, _projectFences) ? FenceRefused("body") : body;
    }

    public IResult Updated(PostLinearProjectUpdateResponse update) => Fenced(update, FencePlan.LinearProjectUpdateWritten);

    public (JsonElement Fields, JsonElement Project) Conflict(LinearProjectChangeConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        var fields = conflict.Fields.Select(f => _projectText.Contains(f.Field, StringComparer.Ordinal) ? Apply(f, FencePlan.LinearProjectConflictField) : Plain(f));
        using var list = JsonDocument.Parse("[" + string.Join(',', fields.Select(static f => f.GetRawText())) + "]");
        return (list.RootElement.Clone(), Apply(conflict.Project, FencePlan.LinearProject));
    }

    public IResult Triage(GetLinearTriageResponse triage) => Fenced(triage, FencePlan.LinearTriage);

    public IResult Lookups(LinearLookupsResponse lookups) => Fenced(lookups, FencePlan.LinearLookups);

    public IResult Connection(LinearConnectionView connection) => Fenced(connection, FencePlan.LinearConnection);

    public IResult Since(LinearSinceResponse since) => Fenced(since, FencePlan.LinearSince);

    public IResult Changed(LinearChangeApplied change) => Fenced(change, FencePlan.LinearIssueChanged);

    public (JsonElement Fields, JsonElement Issue) Conflict(LinearChangeConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        var fields = conflict.Fields.Select(f => _text.Contains(f.Field, StringComparer.Ordinal) ? Apply(f, FencePlan.LinearConflictField) : Plain(f));
        using var list = JsonDocument.Parse("[" + string.Join(',', fields.Select(static f => f.GetRawText())) + "]");
        return (list.RootElement.Clone(), Apply(conflict.Issue, FencePlan.LinearIssue));
    }

    public IResult Commented(CommentLinearIssueResponse comment) => Fenced(comment, FencePlan.LinearCommentWritten);

    public IResult Created(CreateLinearIssueResponse created, string location)
    {
        ArgumentNullException.ThrowIfNull(created);
        return new CreatedJson(location, Fenced(created, FencePlan.LinearIssueCreated, StatusCodes.Status201Created));
    }

    private static Error? Refusal(Dictionary<string, JsonElement>? set, string[] text, string[] fences) =>
        set?.FirstOrDefault(f => text.Contains(f.Key, StringComparer.Ordinal) && f.Value.ValueKind == JsonValueKind.String && Holds(f.Value.GetString(), fences)).Key is { } field
            ? FenceRefused("set." + field)
            : null;

    private static Error FenceRefused(string field) =>
        SindriErrors.InvalidInput.With($"{field} holds the <untrusted> fence that reads put around Linear's text, so nothing was sent (fix: send the plain text, without the fence and its &lt; entities)");

    // why: a new value is never unwrapped, so a fence sent back would reach Linear as text (#5340)
    private static bool Holds(string? text, string[] fences) => text is not null && fences.Any(source => UntrustedFence.Holds(source, text));

    private static JsonElement Unfenced(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && UntrustedFence.Unwrap(FencePlan.LinearIssue.Source, value.GetString() ?? string.Empty) is { } text ? LinearChangeFields.Text(text) : value;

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
