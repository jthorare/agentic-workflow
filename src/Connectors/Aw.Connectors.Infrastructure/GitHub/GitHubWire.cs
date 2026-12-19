using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Connectors.Core.GitHub;

namespace Aw.Connectors.Infrastructure.GitHub;

/// <summary>Reads GitHub's replies: headers, the Link header, and the entries of the issue, comment and pull request replies.</summary>
internal static partial class GitHubWire
{
    public static string? Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    public static Uri? NextLink(HttpResponseMessage response)
    {
        var link = Header(response, "Link");
        return link is not null && NextRel.Match(link) is { Success: true } m && Uri.TryCreate(m.Groups["url"].Value, UriKind.Absolute, out var next) ? next : null;
    }

    public static bool SameOrigin(Uri a, Uri b)
        => string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port;

    /// <summary>Reads one entry; null when it lacks the id, number or a date the cursor needs.</summary>
    public static GitHubIssue? ReadIssue(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var (id, number, created, updated) = (Long(e, "id"), Long(e, "number"), Date(e, "created_at"), Date(e, "updated_at"));
        if (id is null || number is null || created is null || updated is null)
        {
            return null;
        }

        return new GitHubIssue(
            id.Value, (int)number.Value, e.TryGetProperty("pull_request", out _), Str(e, "title"), Str(e, "body"), Str(e, "state"), Author(e), Str(e, "html_url"),
            created.Value, updated.Value, Date(e, "closed_at"), Labels(e), (int)Math.Clamp(Long(e, "comments").GetValueOrDefault(), 0, int.MaxValue));
    }

    /// <summary>Reads one comment; null when it lacks the id, the issue it is on or a date.</summary>
    public static GitHubComment? ReadComment(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var (id, created, updated) = (Long(e, "id"), Date(e, "created_at"), Date(e, "updated_at"));
        var number = IssueNumber(Text(e, "issue_url"));
        return id is null || number is null || created is null || updated is null
            ? null
            : new GitHubComment(id.Value, number.Value, Author(e), Str(e, "body"), created.Value, updated.Value);
    }

    /// <summary>Reads the path of one entry of a pull request's file list; null when it has none.</summary>
    public static string? ReadPath(JsonElement e)
        => e.ValueKind == JsonValueKind.Object && Text(e, "filename") is { Length: > 0 } name ? name : null;

    /// <summary>Reads the merge state of a single pull request, and the same reply as an issue-list entry (#4520; the pull request route has no 'pull_request' marker, so the entry is marked as one here).</summary>
    public static GitHubPullDetail ReadPull(JsonElement e, IReadOnlyList<string> paths)
    {
        var head = e.TryGetProperty("head", out var h) && h.ValueKind == JsonValueKind.Object ? h : (JsonElement?)null;
        // why: the issue entry counts conversation comments only; a pull request's review comments ("review_comments") are comments too, so the queue's count matches GitHub's
        var entry = ReadIssue(e) is { } issue ? issue with { IsPullRequest = true, Comments = (int)Math.Clamp(issue.Comments + Long(e, "review_comments").GetValueOrDefault(), 0, int.MaxValue) } : null;
        return new(Flag(e, "merged"), Flag(e, "draft"), Date(e, "merged_at"), paths, RequestedLogins(e), head is { } sha ? Text(sha, "sha") : null, NullableFlag(e, "mergeable"), head is { } branch ? Text(branch, "ref") : null, entry, HeadRepo(head));
    }

    // 'head.repo' is null when the fork was deleted: the repo is then unknown, never the pull request's own
    private static string? HeadRepo(JsonElement? head)
        => head is { } h && h.TryGetProperty("repo", out var repo) && repo.ValueKind == JsonValueKind.Object ? Text(repo, "full_name") : null;

    /// <summary>Reduces a pull request's review list to each login's latest review: the one with the newest 'submitted_at' (the later entry on a tie), pending and dismissed reviews (GitHub voided the latter) and ones without a login or commit skipped. The commit is the newest review's whatever its state (spec §5.6). The state follows GitHub GraphQL's 'latestReviews': it comes from the login's newest APPROVED, CHANGES_REQUESTED or DISMISSED review (by the same newest rule), so a later COMMENTED review doesn't clear a change request, and a dismissed newest one leaves no verdict (null): the verdict before it does not come back (#4528). It is COMMENTED only when the login gave no verdict and had none dismissed. Ordered by login.</summary>
    public static IReadOnlyList<(string Login, string Commit, string? State)> LatestReviewStates(IEnumerable<JsonElement> reviews)
    {
        Dictionary<string, (string Commit, DateTimeOffset At, string? State)> latest = new(StringComparer.Ordinal);
        Dictionary<string, (DateTimeOffset At, string? State)> verdicts = new(StringComparer.Ordinal);
        foreach (var (login, commit, at, state) in Settled(reviews))
        {
            if (!IsDismissed(state) && IsNewest(latest, login, at, static r => r.At))
            {
                latest[login] = (commit, at, state);
            }

            if (SetsVerdict(state, out var verdict) && IsNewest(verdicts, login, at, static v => v.At))
            {
                verdicts[login] = (at, verdict);
            }
        }

        return [.. latest.OrderBy(static kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value.Commit, verdicts.TryGetValue(kv.Key, out var v) ? v.State : kv.Value.State))];
    }

    // the reviews that count: an object with a login and a commit, not pending; a dismissed one ends a verdict but is never the latest review
    private static IEnumerable<(string Login, string Commit, DateTimeOffset At, string? State)> Settled(IEnumerable<JsonElement> reviews)
    {
        foreach (var review in reviews)
        {
            if (review.ValueKind == JsonValueKind.Object && !string.Equals(Text(review, "state"), "PENDING", StringComparison.OrdinalIgnoreCase)
                && Author(review) is { Length: > 0 } login && Text(review, "commit_id") is { Length: > 0 } commit)
            {
                yield return (login, commit, Date(review, "submitted_at") ?? DateTimeOffset.MinValue, Text(review, "state"));
            }
        }
    }

    /// <summary>The same reduction as <see cref="LatestReviewStates"/> without each review's state.</summary>
    /// <param name="reviews">The review list.</param>
    /// <returns>Each login's latest review's commit, ordered by login.</returns>
    public static IReadOnlyList<(string Login, string Commit)> LatestReviews(IEnumerable<JsonElement> reviews)
        => [.. LatestReviewStates(reviews).Select(static r => (r.Login, r.Commit))];

    /// <summary>Reads 'ahead_by' from a compare reply, or null when it has none.</summary>
    public static int? AheadBy(JsonElement e)
        => e.ValueKind == JsonValueKind.Object && Long(e, "ahead_by") is { } n ? (int)Math.Clamp(n, 0, int.MaxValue) : null;

    // a review at 'at' replaces what the login holds when it is no older (the later entry wins a tie)
    private static bool IsNewest<T>(Dictionary<string, T> held, string login, DateTimeOffset at, Func<T, DateTimeOffset> when)
        => !held.TryGetValue(login, out var seen) || at >= when(seen);

    // an approval or a change request sets the login's verdict to its state; a dismissal sets it to none (null), as GraphQL 'latestReviews' does
    private static bool SetsVerdict(string? state, out string? verdict)
    {
        verdict = VerdictOf(state);
        return verdict is not null || IsDismissed(state);
    }

    private static bool IsDismissed(string? state) => string.Equals(state, "DISMISSED", StringComparison.OrdinalIgnoreCase);

    // a verdict is an approval or a change request; a COMMENTED review is neither and stands on GitHub beside an earlier verdict
    private static string? VerdictOf(string? state)
        => string.Equals(state, "APPROVED", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "CHANGES_REQUESTED", StringComparison.OrdinalIgnoreCase) ? state : null;

    // A team request is a 'requested_teams' entry with no login; only people are listed here.
    private static List<string> RequestedLogins(JsonElement e)
        => e.TryGetProperty("requested_reviewers", out var people) && people.ValueKind == JsonValueKind.Array
            ? [.. people.EnumerateArray().Select(static p => p.ValueKind == JsonValueKind.Object ? Text(p, "login") : null).OfType<string>().Where(static l => l.Length > 0)]
            : [];

    // 'mergeable' is true, false (a conflict) or null while GitHub works it out: null stays unknown, never "can merge"
    private static bool? NullableFlag(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False ? p.ValueKind == JsonValueKind.True : null;

    private static bool Flag(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    private static int? IssueNumber(string? issueUrl)
    {
        var last = issueUrl?[(issueUrl.LastIndexOf('/') + 1)..];
        return int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private static long? Long(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var v) ? v : null;

    private static string? Text(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static string Str(JsonElement e, string name) => Text(e, name) ?? string.Empty;

    private static DateTimeOffset? Date(JsonElement e, string name)
        => DateTimeOffset.TryParse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    private static string? Author(JsonElement e)
        => e.TryGetProperty("user", out var user) && user.ValueKind == JsonValueKind.Object ? Text(user, "login") : null;

    private static List<string> Labels(JsonElement e)
    {
        List<string> names = [];
        if (e.TryGetProperty("labels", out var labels) && labels.ValueKind == JsonValueKind.Array)
        {
            names.AddRange(labels.EnumerateArray().Select(static l => l.ValueKind == JsonValueKind.String ? l.GetString() : Text(l, "name")).OfType<string>());
        }

        return names;
    }

    [GeneratedRegex("<(?<url>[^>]+)>\\s*;\\s*rel=\"next\"", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex NextRel { get; }
}
