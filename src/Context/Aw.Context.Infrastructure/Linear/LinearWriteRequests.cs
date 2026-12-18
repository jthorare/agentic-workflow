using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>The write mutations' requests (Linear hub spec 2026-11-04 §5.2; the project ones are issue 4980's): the operation's text and its variables, nothing sent. A client id is the input's 'id'; an issue or project update carries only the fields that are set.</summary>
internal static class LinearWriteRequests
{
    public const string IssueCreate = "IssueCreate";
    public const string IssueUpdate = "IssueUpdate";
    public const string CommentCreate = "CommentCreate";
    public const string CommentUpdate = "CommentUpdate";
    public const string AttachmentLinkUrl = "AttachmentLinkUrl";
    public const string ProjectCreate = "ProjectCreate";
    public const string ProjectUpdate = "ProjectUpdate";
    public const string ProjectUpdateCreate = "ProjectUpdateCreate";

    public static LinearRequest CreateIssue(LinearIssueDraft draft, LinearClientId clientId)
    {
        JsonObject input = new() { ["id"] = clientId.Value, ["teamId"] = draft.TeamId.Value, ["title"] = draft.Title };
        Put(input, "description", draft.Description);
        Put(input, "stateId", draft.StateId?.Value);
        Put(input, "assigneeId", draft.AssigneeId?.Value);
        Put(input, "priority", draft.Priority);
        Put(input, "estimate", draft.Estimate);
        Put(input, "cycleId", draft.CycleId?.Value);
        Put(input, "projectId", draft.ProjectId?.Value);
        Put(input, "parentId", draft.ParentId?.Value);
        if (draft.LabelIds is { Count: > 0 } labels)
        {
            input["labelIds"] = Ids(labels);
        }

        return Request(IssueCreate, new JsonObject { ["input"] = input });
    }

    public static LinearRequest UpdateIssue(ExternalId issueId, LinearIssueChange change)
    {
        JsonObject input = [];
        Set(input, "title", change.Title.IsSet, JsonValue.Create(change.Title.Value));
        Set(input, "description", change.Description.IsSet, JsonValue.Create(change.Description.Value));
        Set(input, "stateId", change.StateId.IsSet, change.StateId.IsSet ? JsonValue.Create(change.StateId.Value.Value) : null);
        Set(input, "assigneeId", change.AssigneeId.IsSet, JsonValue.Create(change.AssigneeId.Value?.Value));
        Set(input, "priority", change.Priority.IsSet, JsonValue.Create(change.Priority.Value));
        Set(input, "estimate", change.Estimate.IsSet, JsonValue.Create(change.Estimate.Value));
        Set(input, "cycleId", change.CycleId.IsSet, JsonValue.Create(change.CycleId.Value?.Value));
        Set(input, "projectId", change.ProjectId.IsSet, JsonValue.Create(change.ProjectId.Value?.Value));
        Set(input, "parentId", change.ParentId.IsSet, JsonValue.Create(change.ParentId.Value?.Value));
        if (change.LabelIds.IsSet)
        {
            input["labelIds"] = Ids(change.LabelIds.Value ?? []);
        }

        return Request(IssueUpdate, new JsonObject { ["id"] = issueId.Value, ["input"] = input });
    }

    public static LinearRequest CreateComment(ExternalId issueId, string body, LinearClientId clientId, ExternalId? parentId = null)
    {
        JsonObject input = new() { ["id"] = clientId.Value, ["issueId"] = issueId.Value, ["body"] = body };
        Put(input, "parentId", parentId?.Value);
        return Request(CommentCreate, new JsonObject { ["input"] = input });
    }

    public static LinearRequest UpdateComment(ExternalId commentId, string body) =>
        Request(CommentUpdate, new JsonObject { ["id"] = commentId.Value, ["input"] = new JsonObject { ["body"] = body } });

    public static LinearRequest LinkUrl(ExternalId issueId, Uri url, string title) =>
        Request(AttachmentLinkUrl, new JsonObject { ["issueId"] = issueId.Value, ["url"] = url.AbsoluteUri, ["title"] = title });

    public static LinearRequest CreateProject(LinearProjectDraft draft, LinearClientId clientId)
    {
        JsonObject input = new() { ["id"] = clientId.Value, ["name"] = draft.Name, ["teamIds"] = Ids(draft.TeamIds) };
        Put(input, "description", draft.Description);
        Put(input, "leadId", draft.LeadId?.Value);
        Put(input, "startDate", Day(draft.StartDate));
        Put(input, "targetDate", Day(draft.TargetDate));
        return Request(ProjectCreate, new JsonObject { ["input"] = input });
    }

    public static LinearRequest UpdateProject(ExternalId projectId, LinearProjectChange change)
    {
        JsonObject input = [];
        Set(input, "name", change.Name.IsSet, JsonValue.Create(change.Name.Value));
        Set(input, "description", change.Description.IsSet, JsonValue.Create(change.Description.Value ?? ""));   // why: Linear's schema takes no null for a project's description; an empty string clears it
        Set(input, "leadId", change.LeadId.IsSet, JsonValue.Create(change.LeadId.Value?.Value));
        Set(input, "startDate", change.StartDate.IsSet, JsonValue.Create(Day(change.StartDate.Value)));
        Set(input, "targetDate", change.TargetDate.IsSet, JsonValue.Create(Day(change.TargetDate.Value)));
        return Request(ProjectUpdate, new JsonObject { ["id"] = projectId.Value, ["input"] = input });
    }

    public static LinearRequest CreateProjectUpdate(ExternalId projectId, LinearProjectUpdateDraft update) =>
        Request(ProjectUpdateCreate, new JsonObject { ["input"] = new JsonObject { ["id"] = update.ClientId.Value, ["projectId"] = projectId.Value, ["health"] = update.Health, ["body"] = update.Body } });

    // Linear's TimelessDate.
    private static string? Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static LinearRequest Request(string operation, JsonObject variables) => new(LinearOperations.Text(operation), variables);

    private static JsonArray Ids(IReadOnlyList<ExternalId> ids) => new([.. ids.Select(static i => (JsonNode?)JsonValue.Create(i.Value))]);

    private static void Put(JsonObject input, string name, string? value)
    {
        if (value is not null)
        {
            input[name] = value;
        }
    }

    private static void Put(JsonObject input, string name, int? value)
    {
        if (value is { } number)
        {
            input[name] = number;
        }
    }

    private static void Put(JsonObject input, string name, double? value)
    {
        if (value is { } number)
        {
            input[name] = number;
        }
    }

    private static void Set(JsonObject input, string name, bool isSet, JsonNode? value)
    {
        if (isSet)
        {
            input[name] = value;
        }
    }
}
