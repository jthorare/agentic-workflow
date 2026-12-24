using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Connections.Polling;

namespace Aw.Sindri.Infrastructure.Connections.Polling;

/// <summary>Maps the history entries of one Linear issue to catalog events. Text in the fields is provider text: untrusted.</summary>
internal static class LinearEventMapper
{
    internal static IEnumerable<PolledEvent> Map(JsonElement issue, EventKind kind, DateTimeOffset? after, string? viewerId = null)
    {
        if (kind == EventKind.LinearIssueCreated)
        {
            return Created(issue, after, viewerId);
        }

        return kind == EventKind.LinearCommentAdded
            ? Comments(issue, after, viewerId)
            : HistoryNodes(issue, PollJson.Member(issue, "history") ?? default, kind, after, viewerId);
    }

    internal static IEnumerable<PolledEvent> MapHistoryPage(JsonElement issue, JsonElement history, EventKind kind, DateTimeOffset? after, string? viewerId = null) =>
        kind == EventKind.LinearIssueCreated || kind == EventKind.LinearCommentAdded
            ? []
            : HistoryNodes(issue, history, kind, after, viewerId);

    private static IEnumerable<PolledEvent> Created(JsonElement issue, DateTimeOffset? after, string? viewerId)
    {
        var text = PollJson.Text(PollJson.Member(issue, "createdAt"));
        var identifier = PollJson.Text(PollJson.Member(issue, "identifier"));
        if (identifier is not null && PollJson.Time(text) is { } at && (after is null || at > after))
        {
            yield return new PolledEvent($"linear:issue:{identifier}:created", EventKind.LinearIssueCreated, at, IssueFields(issue, viewerId));
        }
    }

    private static IEnumerable<PolledEvent> Comments(JsonElement issue, DateTimeOffset? after, string? viewerId)
    {
        var nodes = PollJson.Member(PollJson.Member(issue, "comments") ?? default, "nodes");
        foreach (var node in nodes is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : default)
        {
            var id = PollJson.Text(PollJson.Member(node, "id"));
            if (id is null || PollJson.Time(PollJson.Text(PollJson.Member(node, "createdAt"))) is not { } at || (after is { } floor && at <= floor))
            {
                continue;
            }

            var fields = IssueFields(issue, viewerId);
            PollJson.Put(fields, "body", PollJson.Text(PollJson.Member(node, "body")));
            PollJson.Put(fields, "author", PollJson.Text(PollJson.Path(node, "user", "name")));
            yield return new PolledEvent($"linear:comment:{id}", EventKind.LinearCommentAdded, at, fields);
        }
    }

    private static IEnumerable<PolledEvent> HistoryNodes(JsonElement issue, JsonElement history, EventKind kind, DateTimeOffset? after, string? viewerId)
    {
        if (PollJson.Member(history, "nodes") is not { ValueKind: JsonValueKind.Array } nodes)
        {
            yield break;
        }

        var context = new IssueContext(issue, viewerId);
        foreach (var node in nodes.EnumerateArray())
        {
            var id = PollJson.Text(PollJson.Member(node, "id"));
            var at = PollJson.Time(PollJson.Text(PollJson.Member(node, "createdAt")));
            if (id is null || at is null || (after is { } floor && at <= floor))
            {
                continue;
            }

            foreach (var polled in Events(context, node, kind, id, at.Value))
            {
                yield return polled;
            }
        }
    }

    private static IEnumerable<PolledEvent> Events(IssueContext context, JsonElement node, EventKind kind, string historyId, DateTimeOffset at)
    {
        if (kind == EventKind.LinearIssueLabeled)
        {
            return LabelEvents(context, node, historyId, at);
        }

        if (kind == EventKind.LinearIssueStateChanged)
        {
            return StateEvent(context, node, historyId, at);
        }

        return kind == EventKind.LinearIssueAssigned ? AssigneeEvent(context, node, historyId, at) : [];
    }

    private static IEnumerable<PolledEvent> LabelEvents(IssueContext context, JsonElement node, string historyId, DateTimeOffset at)
    {
        if (PollJson.Member(node, "addedLabels") is not { ValueKind: JsonValueKind.Array } labels)
        {
            yield break;
        }

        foreach (var label in labels.EnumerateArray())
        {
            if (PollJson.Text(PollJson.Member(label, "id")) is not { } labelId || PollJson.Text(PollJson.Member(label, "name")) is not { } name)
            {
                continue;
            }

            var fields = IssueFields(context.Issue, context.ViewerId);
            fields["label"] = name;
            fields["labelId"] = labelId;
            yield return new PolledEvent($"linear:{historyId}:label:{labelId}", EventKind.LinearIssueLabeled, at, fields);
        }
    }

    private static IEnumerable<PolledEvent> StateEvent(IssueContext context, JsonElement node, string historyId, DateTimeOffset at)
    {
        if (PollJson.Text(PollJson.Path(node, "toState", "name")) is not { } to || PollJson.Text(PollJson.Path(node, "toState", "id")) is not { } stateId)
        {
            yield break;
        }

        var fields = IssueFields(context.Issue, context.ViewerId);
        fields["to"] = to;
        fields["toStateId"] = stateId;
        PollJson.Put(fields, "from", PollJson.Text(PollJson.Path(node, "fromState", "name")));
        yield return new PolledEvent($"linear:{historyId}:state:{stateId}", EventKind.LinearIssueStateChanged, at, fields);
    }

    private static IEnumerable<PolledEvent> AssigneeEvent(IssueContext context, JsonElement node, string historyId, DateTimeOffset at)
    {
        if (PollJson.Text(PollJson.Path(node, "toAssignee", "id")) is not { } toAssigneeId)
        {
            yield break;
        }

        var fields = IssueFields(context.Issue, context.ViewerId);
        fields["toAssigneeId"] = toAssigneeId;
        PollJson.Put(fields, "toAssignee", PollJson.Text(PollJson.Path(node, "toAssignee", "name")));
        PollJson.Put(fields, "fromAssigneeId", PollJson.Text(PollJson.Path(node, "fromAssignee", "id")));
        PollJson.Put(fields, "fromAssignee", PollJson.Text(PollJson.Path(node, "fromAssignee", "name")));
        yield return new PolledEvent($"linear:{historyId}:assigned:{toAssigneeId}", EventKind.LinearIssueAssigned, at, fields);
    }

    private readonly record struct IssueContext(JsonElement Issue, string? ViewerId);

    private static Dictionary<string, string> IssueFields(JsonElement issue, string? viewerId)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        PollJson.Put(fields, "viewerId", viewerId);
        PollJson.Put(fields, "issueId", PollJson.Text(PollJson.Member(issue, "id")));
        PollJson.Put(fields, "identifier", PollJson.Text(PollJson.Member(issue, "identifier")));
        PollJson.Put(fields, "title", PollJson.Text(PollJson.Member(issue, "title")));
        PollJson.Put(fields, "description", PollJson.Text(PollJson.Member(issue, "description")));
        PollJson.Put(fields, "url", PollJson.Text(PollJson.Member(issue, "url")));
        PollJson.Put(fields, "teamId", PollJson.Text(PollJson.Path(issue, "team", "id")));
        PollJson.Put(fields, "teamKey", PollJson.Text(PollJson.Path(issue, "team", "key")));
        PollJson.Put(fields, "currentAssigneeId", PollJson.Text(PollJson.Path(issue, "assignee", "id")));
        PollJson.Put(fields, "currentAssignee", PollJson.Text(PollJson.Path(issue, "assignee", "name")));
        PollJson.Put(fields, "stateId", PollJson.Text(PollJson.Path(issue, "state", "id")));
        PollJson.Put(fields, "stateName", PollJson.Text(PollJson.Path(issue, "state", "name")));
        PollJson.Put(fields, "stateType", PollJson.Text(PollJson.Path(issue, "state", "type")));
        if (LabelIds(issue) is { } labelIds)
        {
            fields["labelIds"] = labelIds;
        }

        return fields;
    }

    private static string? LabelIds(JsonElement issue)
    {
        if (PollJson.Member(PollJson.Member(issue, "labels") ?? default, "nodes") is not { ValueKind: JsonValueKind.Array } nodes)
        {
            return null;
        }

        var array = new JsonArray();
        foreach (var label in nodes.EnumerateArray())
        {
            if (PollJson.Text(PollJson.Member(label, "id")) is { } id)
            {
                array.Add((JsonNode?)JsonValue.Create(id));
            }
        }

        return array.ToJsonString();
    }
}
