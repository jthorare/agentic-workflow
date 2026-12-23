using System.Globalization;
using System.Text.Json;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Github;

/// <summary>Reads the JSON `gh` prints and the one line `git ls-remote` prints. Anything unexpected is "nothing", never an exception.</summary>
public static partial class GhJson
{
    /// <summary>Reads `gh pr view --json headRefOid,headRefName,isDraft,title,state`.</summary>
    /// <param name="json">The output.</param>
    /// <returns>The pull request, or null when the output is not a JSON object.</returns>
    public static PrDetails? View(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? Details(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads `gh pr view --json state,number,isDraft,headRefOid,mergeable,title,headRefName,baseRefName,reviewDecision,latestReviews,comments`: one pull request with the fields a listing row holds.</summary>
    /// <param name="json">The output.</param>
    /// <param name="number">The pull request number asked for (the output's own number is not read).</param>
    /// <returns>The pull request, or null when the output is not a JSON object.</returns>
    public static PrView? Pull(string json, int number)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? View(document.RootElement, number) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads `gh pr list --json number,state,isDraft,headRefOid,mergeable` (and reviewDecision,latestReviews,comments when asked).</summary>
    /// <param name="json">The output.</param>
    /// <returns>The pull requests, or null when the output is not a JSON array.</returns>
    public static IReadOnlyList<PrView>? List(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("number", out var number) && number.TryGetInt32(out _))
                    .Select(item => View(item, item.GetProperty("number").GetInt32()))]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads `gh pr list --json number,state,headRefName,headRefOid,mergedAt,closedAt`.</summary>
    /// <param name="json">The output.</param>
    /// <returns>The pull requests, or null when the output is not a JSON array.</returns>
    public static IReadOnlyList<PrBranch>? Branches(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("number", out var number) && number.TryGetInt32(out _))
                    .Select(item => new PrBranch(item.GetProperty("number").GetInt32(), State(Text(item, "state")), Text(item, "headRefName"), Text(item, "headRefOid"), Ended(item)))]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the sha from `git ls-remote origin main`.</summary>
    /// <param name="output">The output: "&lt;sha&gt;&lt;tab&gt;refs/heads/main".</param>
    /// <returns>The sha, or null when the output has none.</returns>
    public static string? RemoteSha(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var first = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()?.Split('\t', ' ')[0];
        return first is { Length: >= 7 } ? first : null;
    }

    /// <summary>Reads `gh pr view --json mergeCommit`.</summary>
    /// <param name="json">The output: {"mergeCommit":{"oid":"..."}}.</param>
    /// <returns>The merge commit's sha, or null when there is none (not merged yet, or unexpected output).</returns>
    public static string? MergeCommit(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var sha = root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("mergeCommit", out var commit)
                && commit.ValueKind == JsonValueKind.Object
                ? Text(commit, "oid")
                : string.Empty;
            return sha.Length >= 7 ? sha : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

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
            if (state is "APPROVED" or "CHANGES_REQUESTED" or "DISMISSED")
            {
                latest[Child(review, "author") is { } author ? Text(author, "login") : string.Empty] = state;
            }
        }

        return [.. latest.Where(one => one.Value == "CHANGES_REQUESTED").Select(one => one.Key.Length == 0 ? "a reviewer" : one.Key)];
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
        var finished = Text(run, "status") == "completed";
        var conclusion = Text(run, "conclusion");
        return finished && conclusion is "success" or "skipped" or "neutral"
            ? null
            : new RequiredCheck("workflow " + Text(run, "name"), finished ? conclusion : Text(run, "status"), finished ? "fail" : "pending");
    }

    /// <summary>Reads `gh pr checks --required --json name,state,bucket`.</summary>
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
                    .Select(item => new RequiredCheck(Text(item, "name"), Text(item, "state"), Text(item, "bucket")))]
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
            : [.. rows.Select(parts => new RequiredCheck(parts[0].Trim(), parts[1].Trim(), parts[1].Trim()))];
    }

    /// <summary>Reads the GraphQL answer of the merge-queue query (`gh api graphql`).</summary>
    /// <param name="json">The output: {"data":{"repository":{"pullRequest":{...}}}}.</param>
    /// <returns>The queue facts, or null when the output has no pull request.</returns>
    public static MergeQueueView? QueueView(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return Child(document.RootElement, "data") is { } data && Child(data, "repository") is { } repository && Child(repository, "pullRequest") is { } pull
                ? QueueView(pull)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static MergeQueueView QueueView(JsonElement pull)
    {
        var entry = Child(pull, "mergeQueueEntry");
        var state = entry is { } found ? Text(found, "state") : string.Empty;
        var reason = RemovedReason(pull);
        return new MergeQueueView(Flag(pull, "isMergeQueueEnabled"), Flag(pull, "isInMergeQueue"), entry is { } e ? Whole(e, "position") : null, state.Length > 0 ? state : null, reason.Length > 0 ? reason : null)
        {
            Stacked = Child(pull, "stack") is not null,
        };
    }

    // The reason of the latest "removed from the merge queue" event; empty when there is none.
    private static string RemovedReason(JsonElement pull)
    {
        var nodes = Child(pull, "timelineItems") is { } items && items.TryGetProperty("nodes", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : [];
        return nodes.Count > 0 && nodes[^1].ValueKind == JsonValueKind.Object ? Text(nodes[^1], "reason") : string.Empty;
    }

    private static int? Whole(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static JsonElement? Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static PrView View(JsonElement item, int number) => new(
        number,
        State(Text(item, "state")),
        Flag(item, "isDraft"),
        Text(item, "headRefOid"),
        Text(item, "mergeable"))
    {
        HeadBranch = Text(item, "headRefName"),
        BaseBranch = Text(item, "baseRefName"),
        Review = Review(item),
        Comments = Comments(item),
    };

    // The count of conversation comments and the newest one somebody else wrote (#4953); null when the output holds no comments (the poll
    // did not ask). viewerDidAuthor marks a comment by the account gh runs as, which is the account the team's lanes comment with.
    private static PrComments? Comments(JsonElement item)
    {
        if (!item.TryGetProperty("comments", out var comments) || comments.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        (JsonElement Comment, DateTimeOffset At)? newest = null;
        foreach (var comment in comments.EnumerateArray().Where(static comment => comment.ValueKind == JsonValueKind.Object && !Flag(comment, "viewerDidAuthor")))
        {
            if (Time(comment, "createdAt") is { } at && (newest is not { } seen || at > seen.At))
            {
                newest = (comment, at);
            }
        }

        return newest is { } found
            ? new PrComments(comments.GetArrayLength(), Child(found.Comment, "author") is { } author ? Text(author, "login") : null, found.At)
            : new PrComments(comments.GetArrayLength(), Author: null, At: null);
    }

    private static PrDetails Details(JsonElement item) => new(Text(item, "headRefOid"), Text(item, "headRefName"), Flag(item, "isDraft"), Text(item, "title"), State(Text(item, "state")), Ended(item));

    // mergedAt for a merged pull request, closedAt for a closed one; null while open, when the field is missing, null or not a date. gh prints a never-set time as year 1, which is no time either.
    private static DateTimeOffset? Ended(JsonElement item) => State(Text(item, "state")) switch
    {
        PrState.Merged => Time(item, "mergedAt"),
        PrState.Closed => Time(item, "closedAt"),
        PrState.Open => null,
        _ => null,
    };

    private static DateTimeOffset? Time(JsonElement item, string name) =>
        DateTimeOffset.TryParse(Text(item, name), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) && time.Year > 1 ? time : null;

    private static PrState State(string state) => state.ToUpperInvariant() switch
    {
        "MERGED" => PrState.Merged,
        "CLOSED" => PrState.Closed,
        _ => PrState.Open,
    };

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static bool Flag(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
