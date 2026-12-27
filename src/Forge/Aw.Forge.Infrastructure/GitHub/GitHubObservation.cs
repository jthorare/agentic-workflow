using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>
/// One strict reading of a GitHub pull request (issue 5222, PR 1). It reads the target (the pull and its base branch), every
/// page of the inline comments, reviews, conversation comments, thread flags, check runs and statuses at the pinned head and
/// the ruleset policy, then reads the target again. Every read is a GET or a GraphQL query; nothing is written. Whatever
/// could not be read completely becomes a gap. A throttle stops the reading at once. Lists: GitHubObservation.Lists.cs;
/// threads: .Threads.cs; policy: .Policy.cs; the target: .Target.cs.
/// </summary>
internal sealed partial class GitHubObservation(
    GitHubApi api,
    ForgeRef pull,
    TimeProvider clock,
    Func<string, IReadOnlyList<JsonElement>, CancellationToken, ValueTask<IReadOnlyList<JsonElement>>> current)
{
    /// <summary>The most pages one list may take: 100 items a page, so 3000 items, GitHub's own cap on a pull request's files.</summary>
    internal const int PageLimit = 30;

    private readonly List<ObservationGap> _gaps = [];
    private readonly string _repoPath = $"/repos/{pull.Owner}/{pull.Repo}";
    private TimeSpan? _retryAfter;
    private long _repoId;
    private bool _stopped;

    internal async ValueTask<Result<PullObservation>> Run(CancellationToken cancellationToken)
    {
        var sentBefore = api.Sent;
        var before = await Target(cancellationToken).ConfigureAwait(false);
        if (before.IsError)
        {
            return before.Error;
        }

        if (before.Value.Target is not { } pinned)
        {
            return Finish(ObservationParts.Empty(pull), sentBefore);
        }

        _repoId = pinned.RepoId;
        var target = pinned with { MergeBase = await MergeBase(pinned, cancellationToken).ConfigureAwait(false) };
        var parts = await Read(target, before.Value.Branch, cancellationToken).ConfigureAwait(false);
        await Recheck(target, cancellationToken).ConfigureAwait(false);
        return Finish(parts, sentBefore);
    }

    private static readonly string[] _writing = ["admin", "write"];

    // why: an approval counts only from somebody who can write; the author association doesn't prove that, and a permission that can't be read is a no
    private async ValueTask<HashSet<string>> Writers(IReadOnlyList<JsonElement> reviews, CancellationToken cancellationToken)
    {
        var writers = new HashSet<string>(StringComparer.Ordinal);
        var approvers = reviews
            .Where(static r => string.Equals(r.Str("state"), "APPROVED", StringComparison.Ordinal))
            .Select(static r => r.Str("user", "login"))
            .Where(static l => l.Length > 0)
            .Distinct(StringComparer.Ordinal);
        foreach (var login in approvers)
        {
            var reply = await api.Call(pull.Host, HttpMethod.Get, $"{_repoPath}/collaborators/{Uri.EscapeDataString(login)}/permission", body: null, cancellationToken).ConfigureAwait(false);
            if (reply.IsSuccess && reply.Value.Ok && _writing.Contains(reply.Value.Body.Str("permission"), StringComparer.Ordinal))
            {
                _ = writers.Add(login);
            }
        }

        return writers;
    }

    private async ValueTask<ObservationParts> Read(ObservedTarget target, JsonElement branch, CancellationToken cancellationToken)
    {
        var pullPath = Inv.S($"{_repoPath}/pulls/{pull.Number}");
        var inline = await List("inline-comments", pullPath + "/comments?per_page=100", arrayProperty: null, cancellationToken).ConfigureAwait(false);
        var reviews = await List("reviews", pullPath + "/reviews?per_page=100", arrayProperty: null, cancellationToken).ConfigureAwait(false);
        var comments = await List("comments", Inv.S($"{_repoPath}/issues/{pull.Number}/comments?per_page=100"), arrayProperty: null, cancellationToken).ConfigureAwait(false);
        var (flags, total) = await ThreadFlags(cancellationToken).ConfigureAwait(false);
        var runs = await List("check-runs", $"{_repoPath}/commits/{target.Head}/check-runs?per_page=100&filter=latest", "check_runs", cancellationToken).ConfigureAwait(false);
        var statuses = await List("statuses", $"{_repoPath}/commits/{target.Head}/statuses?per_page=100", arrayProperty: null, cancellationToken, missingIsEmpty: true).ConfigureAwait(false);
        var required = await Required(target.BaseRef, branch, cancellationToken).ConfigureAwait(false);

        var writers = await Writers(reviews, cancellationToken).ConfigureAwait(false);
        var threads = Threads(inline, flags);
        // why: a replaced run is marked and kept, so what else reads the observation judges every run as before
        var counted = (await current(target.Head, runs, cancellationToken).ConfigureAwait(false)).Select(static r => r.Long("id")).ToHashSet();
        var checks = Checks(target.Head, runs, counted, statuses);
        return new ObservationParts(
            target,
            threads,
            [.. reviews.Select(r => ObservationParts.Review(r) with { CanWrite = writers.Contains(r.Str("user", "login")) })],
            [.. comments.Select(ObservationParts.Comment)],
            checks,
            required,
            new ObservationCounts(0, threads.Count, total, inline.Count, reviews.Count, comments.Count, checks.Count));
    }

    private PullObservation Finish(ObservationParts parts, int sentBefore)
    {
        var counts = parts.Counts with { Requests = api.Sent - sentBefore };
        return new PullObservation(parts.Target, clock.GetUtcNow(), [.. _gaps], _retryAfter, counts, parts.Threads, parts.Reviews, parts.Comments, parts.Checks, parts.Required, parts.Digest());
    }

    private void Add(ObservationGapKind kind, string source, string detail) => _gaps.Add(new ObservationGap(kind, source, detail));

    private List<ObservedCheck> Checks(string head, List<JsonElement> runs, HashSet<long> counted, List<JsonElement> statuses)
    {
        var checks = new List<ObservedCheck>();
        foreach (var run in runs)
        {
            if (ObservationParts.Run(run, head) is { } check)
            {
                checks.Add(check with { Replaced = !counted.Contains(run.Long("id")) });
            }
            else
            {
                Add(ObservationGapKind.HeadProvenanceMissing, "check-runs", "a check run is not tied to the head");
            }
        }

        checks.AddRange(ObservationParts.Statuses(statuses, head));
        return checks;
    }

    private static bool IsFatal(Error error) =>
        error.Code == ForgeErrors.Unauthorized.Code || error.Code == ForgeErrors.HostNotAllowed.Code;
}
