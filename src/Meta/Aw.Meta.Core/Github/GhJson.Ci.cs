using System.Text.Json;

namespace Aw.Meta.Core.Github;

// What a CI gate reads from gh: the pull request, its checks and the head's Actions runs.
public static partial class GhJson
{
    /// <summary>Reads `gh pr view --json headRefOid,baseRefName,reviewDecision,mergeStateStatus`, with `reviews` when asked for.</summary>
    /// <param name="json">The output.</param>
    /// <returns>What a CI gate reads, or null when the output is not a JSON object.</returns>
    public static PrCiState? CiView(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var item = document.RootElement;
            return item.ValueKind == JsonValueKind.Object
                ? new PrCiState(Text(item, "headRefOid"), Text(item, "baseRefName"), Text(item, "reviewDecision"), Text(item, "mergeStateStatus")) { ChangesRequestedBy = ChangesRequested(item) }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // GitHub lists reviews oldest first. A comment after a change request does not withdraw it, so comments are not counted.
    private static string[]? ChangesRequested(JsonElement pull)
    {
        if (!pull.TryGetProperty("reviews", out var reviews) || reviews.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var latest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var review in reviews.EnumerateArray())
        {
            var state = Text(review, "state");
            if (string.Equals(state, "APPROVED", StringComparison.Ordinal) || string.Equals(state, "CHANGES_REQUESTED", StringComparison.Ordinal) || string.Equals(state, "DISMISSED", StringComparison.Ordinal))
            {
                latest[Child(review, "author") is { } author ? Text(author, "login") : string.Empty] = state;
            }
        }

        return [.. latest.Where(one => string.Equals(one.Value, "CHANGES_REQUESTED", StringComparison.Ordinal)).Select(one => one.Key.Length == 0 ? "a reviewer" : one.Key)];
    }

    /// <summary>Reads the Actions runs of a commit (`gh api repos/{owner}/{repo}/actions/runs?head_sha=...`) and keeps the newest run per workflow and event.</summary>
    /// <param name="json">The output.</param>
    /// <returns>The newest runs that are not finished and green, as checks named "workflow NAME"; null when the output is not that answer or does not hold every run.</returns>
    public static IReadOnlyList<RequiredCheck>? OpenWorkflowRuns(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("workflow_runs", out var runs) || runs.ValueKind != JsonValueKind.Array
                || Whole(root, "total_count") is not { } total || total > runs.GetArrayLength())
            {
                return null;
            }

            return [.. runs.EnumerateArray()
                .GroupBy(run => (Workflow: Whole(run, "workflow_id"), Event: Text(run, "event")))
                .Select(group => group.MaxBy(run => Whole(run, "run_number")))
                .Select(Open)
                .OfType<RequiredCheck>()];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static RequiredCheck? Open(JsonElement run)
    {
        var finished = string.Equals(Text(run, "status"), "completed", StringComparison.Ordinal);
        var conclusion = Text(run, "conclusion");
        if (finished && (string.Equals(conclusion, "success", StringComparison.Ordinal) || string.Equals(conclusion, "skipped", StringComparison.Ordinal) || string.Equals(conclusion, "neutral", StringComparison.Ordinal)))
        {
            return null;
        }

        var ended = string.Equals(conclusion, "cancelled", StringComparison.Ordinal) ? "cancel" : "fail";
        return new RequiredCheck("workflow " + Text(run, "name"), finished ? conclusion : Text(run, "status"), finished ? ended : "pending") { Link = Text(run, "html_url") };
    }

    /// <summary>Reads `gh pr checks --required --json name,state,bucket,link`.</summary>
    /// <param name="json">The output.</param>
    /// <returns>The checks, or null when the output is not a JSON array.</returns>
    public static IReadOnlyList<RequiredCheck>? Checks(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.Object)
                    .Select(item => new RequiredCheck(Text(item, "name"), Text(item, "state"), Text(item, "bucket")) { Link = Text(item, "link") })]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the plain output of `gh pr checks --required` (older gh has no --json): one line per check, "name&lt;tab&gt;bucket&lt;tab&gt;elapsed&lt;tab&gt;url".</summary>
    /// <param name="text">The output.</param>
    /// <returns>The checks; the bucket stands in for the state. Null when a line has no name or no bucket: a required check must not be dropped by a misread.</returns>
    public static IReadOnlyList<RequiredCheck>? ChecksFromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line => line.Split('\t')).ToList();
        return rows.Exists(parts => parts.Length < 2 || parts[0].Trim().Length == 0)
            ? null
            : [.. rows.Select(parts => new RequiredCheck(parts[0].Trim(), parts[1].Trim(), parts[1].Trim()) { Link = parts.Length > 3 ? parts[3].Trim() : string.Empty })];
    }
}
