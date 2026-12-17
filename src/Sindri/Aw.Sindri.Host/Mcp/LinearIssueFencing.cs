using System.Text.Json;
using Aw.Context.Core.Trust;
using Aw.Kernel.Json;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The Linear issue list's fencing for a session (<see cref="McpFencing"/> with <see cref="FencePlan.LinearIssues"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class LinearIssueFencing(JsonSerializerOptions json) : ILinearIssueFencing
{
    public IResult List(ListLinearIssuesResponse list)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(list, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.LinearIssues).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }

    public IResult One(GetLinearIssueResponse issue)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(issue, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.LinearIssue).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }

    public ChangeLinearIssueBody Opened(ChangeLinearIssueBody body) =>
        body.Opened is { } opened ? body with { Opened = opened.ToDictionary(static f => f.Key, static f => PlainText(f.Value), StringComparer.Ordinal) } : body;

    public (JsonElement Fields, JsonElement Issue) Conflict(LinearChangeConflict conflict)
    {
        // why: only a title and a description are text somebody typed; the other fields hold ids and a number, which a session needs as they are
        LinearFieldConflict[] fields = [.. conflict.Fields.Select(static f => f.Field is LinearChangeFields.Title or LinearChangeFields.Description ? f with { Opened = FencedText(f.Opened), Linear = FencedText(f.Linear) } : f)];
        return (JsonSerializer.SerializeToElement(fields, json.GetTypeInfo(typeof(LinearFieldConflict[]))),
            McpFencing.Apply(JsonSerializer.SerializeToElement(conflict.Issue, json.GetTypeInfo(typeof(GetLinearIssueResponse))), FencePlan.LinearIssue));
    }

    private static JsonElement PlainText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && UntrustedFence.Unwrap(FencePlan.LinearIssue.Source, value.GetString() ?? string.Empty) is { } text ? LinearChangeFields.Text(text) : value;

    private static JsonElement FencedText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? LinearChangeFields.Text(UntrustedFence.Wrap(FencePlan.LinearIssue.Source, author: null, value.GetString() ?? string.Empty)) : value;
}
