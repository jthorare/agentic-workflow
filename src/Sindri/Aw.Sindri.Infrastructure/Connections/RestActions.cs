using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Infrastructure.Connections;

/// <summary>The rest actions each preset offers, one small fixed list per preset (a new action is a code change and a review, never a connection setting).</summary>
internal static class RestActions
{
    private static readonly IReadOnlyDictionary<string, string> _closedIssueBody = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["state"] = "closed",
    };

    private static readonly string[] _workflowRunFields =
    [
        "id",
        "workflow_id",
        "name",
        "display_title",
        "head_sha",
        "head_branch",
        "event",
        "status",
        "conclusion",
        "html_url",
        "created_at",
        "updated_at",
        "run_number",
        "run_attempt",
    ];

    private static readonly Dictionary<string, IReadOnlyList<RestAction>> _byPreset = new(StringComparer.Ordinal)
    {
        ["github"] =
        [
            new("create_issue", "Open an issue: owner, repo, title, body.", HttpMethod.Post, "api.github.com", "/repos/{owner}/{repo}/issues"),
            new("get_issue", "Read one issue: owner, repo, number.", HttpMethod.Get, "api.github.com", "/repos/{owner}/{repo}/issues/{number}"),
            new("list_issues", "List a repo's issues: owner, repo, optional state.", HttpMethod.Get, "api.github.com", "/repos/{owner}/{repo}/issues"),
            new("close_issue", "Close an issue: owner, repo, number, optional state_reason.", HttpMethod.Patch, "api.github.com", "/repos/{owner}/{repo}/issues/{number}", BodyDefaults: _closedIssueBody),
            new("get_pull", "Read one pull request: owner, repo, number.", HttpMethod.Get, "api.github.com", "/repos/{owner}/{repo}/pulls/{number}"),
            new("get_pr_checks", "List check runs for a commit or PR ref: owner, repo, ref, optional check_name, optional status, optional filter, optional per_page.", HttpMethod.Get, "api.github.com", "/repos/{owner}/{repo}/commits/{ref}/check-runs"),
            new("list_runs", "List a repo's workflow runs: owner, repo, optional branch, optional per_page.", HttpMethod.Get, "api.github.com", "/repos/{owner}/{repo}/actions/runs", ProjectResponse: ProjectWorkflowRuns),
            new("add_comment", "Comment on an issue or pull request: owner, repo, number, body.", HttpMethod.Post, "api.github.com", "/repos/{owner}/{repo}/issues/{number}/comments"),
        ],
        ["slack"] =
        [
            new("post_message", "Post a message: channel, text.", HttpMethod.Post, "slack.com", "/api/chat.postMessage"),
        ],
    };

    /// <summary>Gets a preset's actions.</summary>
    /// <param name="preset">The preset key, or null for a hand-made connection.</param>
    /// <returns>The actions; empty when the preset has none.</returns>
    public static IReadOnlyList<RestAction> For(string? preset) => preset is not null && _byPreset.TryGetValue(preset, out var actions) ? actions : [];

    // why: raw GitHub actions/runs payloads embed full repository, head_repository, actor and commit blobs (~14 KB per run), exceeding NodeRunLimits.PayloadBytes at per_page >= 5
    private static string ProjectWorkflowRuns(string body)
    {
        if (TryParseWorkflowRuns(body) is not var (root, runs))
        {
            return body;
        }

        var projected = new JsonObject();
        if (root.TryGetPropertyValue("total_count", out var totalCount))
        {
            projected["total_count"] = totalCount?.DeepClone();
        }

        var compactRuns = new JsonArray();
        foreach (var item in runs)
        {
            compactRuns.Add(item is JsonObject run ? CompactWorkflowRun(run) : item?.DeepClone());
        }

        projected["workflow_runs"] = compactRuns;
        return projected.ToJsonString();
    }

    private static (JsonObject Root, JsonArray Runs)? TryParseWorkflowRuns(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body) is JsonObject root && root["workflow_runs"] is JsonArray runs
                ? (root, runs)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject CompactWorkflowRun(JsonObject run)
    {
        var compact = new JsonObject();
        foreach (var field in _workflowRunFields)
        {
            if (run.TryGetPropertyValue(field, out var value))
            {
                compact[field] = value?.DeepClone();
            }
        }

        if (run["repository"] is JsonObject repo && repo.TryGetPropertyValue("full_name", out var fullName) && fullName is not null)
        {
            compact["repository"] = new JsonObject { ["full_name"] = fullName.DeepClone() };
        }

        return compact;
    }
}
