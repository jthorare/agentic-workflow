using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>Strict paging: every page of a list, or a gap that says why not. A next link is followed only on the same origin.</summary>
internal sealed partial class GitHubObservation
{
    private async ValueTask<List<JsonElement>> List(string source, string path, string? arrayProperty, CancellationToken cancellationToken, bool missingIsEmpty = false)
    {
        var walk = new PageWalk(source, arrayProperty, missingIsEmpty, GitHubApi.Rest(pull.Host, path));
        for (var page = 1; !_stopped && walk.Url is { } url; page++)
        {
            var sent = await api.StrictGet(pull.Host, url, cancellationToken).ConfigureAwait(false);
            walk.Url = Step(walk, page, url, sent);
        }

        if (walk.Finished && walk.Total is { } expected && expected != walk.Items.Count)
        {
            Add(ObservationGapKind.CountMismatch, source, Inv.S($"read {walk.Items.Count} of the {expected} the forge reported"));
        }

        return Distinct(source, walk.Items);
    }

    // Reads one page into the walk; returns the next page's URL, or null when the list ended or a gap stopped it.
    private Uri? Step(PageWalk walk, int page, Uri current, Result<GitHubReply> sent)
    {
        if (!Usable(walk.Source, sent, walk.MissingIsEmptyOn(page), out var reply) || reply is null)
        {
            walk.Finished = reply is null && !_gaps.Exists(g => g.Source == walk.Source);
            return null;
        }

        var list = walk.ArrayProperty is null ? reply.Body : reply.Body.At(walk.ArrayProperty) ?? default;
        if (reply.Malformed || list.ValueKind != JsonValueKind.Array)
        {
            Add(ObservationGapKind.MalformedList, walk.Source, Inv.S($"page {page} was not a list"));
            return null;
        }

        walk.Total = walk.ArrayProperty is not null && reply.Body.At("total_count") is { ValueKind: JsonValueKind.Number } t ? t.GetInt64() : walk.Total;
        walk.Items.AddRange(list.EnumerateArray().Select(e => e.Clone()));
        return Next(walk, page, current, reply);
    }

    private Uri? Next(PageWalk walk, int page, Uri current, GitHubReply reply)
    {
        (ObservationGapKind? Kind, string Detail) verdict = reply switch
        {
            { BadNext: true } => (ObservationGapKind.MalformedList, "named a next page that is not a link"),
            { Next: null } => (null, string.Empty),
            { Next: { } n } when !SameList(n, current) => (ObservationGapKind.ForeignContinuation, "pointed the next page at another host or list; it was not followed"),
            { Next: { } n } when !walk.Seen.Add(n.AbsoluteUri) => (ObservationGapKind.RepeatedCursor, "repeated a next page already read"),
            _ when page >= PageLimit => (ObservationGapKind.PageLimit, Inv.S($"reached the {PageLimit}-page limit with pages left")),
            _ => (null, string.Empty),
        };
        if (verdict.Kind is { } kind)
        {
            Add(kind, walk.Source, Inv.S($"page {page} {verdict.Detail}"));
            return null;
        }

        walk.Finished = reply.Next is null;
        return reply.Next;
    }

    // A next link stays on this list: the same origin, and the same path or GitHub's id form of it
    // (/repos/<owner>/<repo>/x becomes /repositories/<the id read from the pull>/x).
    private bool SameList(Uri next, Uri current)
    {
        if (!GitHubApi.SameOrigin(next, current))
        {
            return false;
        }

        var named = Inv.S($"/repos/{pull.Owner}/{pull.Repo}/");
        var byId = Inv.S($"/repositories/{_repoId}/");
        var path = current.AbsolutePath.Replace(named, byId, StringComparison.OrdinalIgnoreCase);
        return string.Equals(next.AbsolutePath, current.AbsolutePath, StringComparison.Ordinal)
            || (_repoId > 0 && string.Equals(next.AbsolutePath, path, StringComparison.Ordinal));
    }

    // why: a list that shifts while it is paged can return one item twice; the same content twice is harmless, different content is not
    private List<JsonElement> Distinct(string source, List<JsonElement> items)
    {
        var byId = new Dictionary<long, string>();
        var kept = new List<JsonElement>();
        foreach (var item in items)
        {
            var id = item.Long("id");
            var text = item.GetRawText();
            if (id != 0 && byId.TryGetValue(id, out var earlier))
            {
                if (!string.Equals(earlier, text, StringComparison.Ordinal))
                {
                    Add(ObservationGapKind.ConflictingDuplicate, source, Inv.S($"id {id} came back twice with different content"));
                }

                continue;
            }

            if (id != 0)
            {
                byId[id] = text;
            }

            kept.Add(item);
        }

        return kept;
    }

    private async ValueTask<Result<JsonElement?>> Get(string source, string path, CancellationToken cancellationToken)
    {
        if (_stopped)
        {
            return Results.Success(default(JsonElement?));
        }

        var sent = await api.StrictGet(pull.Host, GitHubApi.Rest(pull.Host, path), cancellationToken).ConfigureAwait(false);
        return Body(source, sent);
    }

    private Result<JsonElement?> Body(string source, Result<GitHubReply> sent)
    {
        if (sent.IsError && IsFatal(sent.Error))
        {
            return sent.Error;
        }

        return Usable(source, sent, missingIsEmpty: false, out var reply) && reply is not null
            ? Results.Success<JsonElement?>(reply.Body)
            : Results.Success(default(JsonElement?));
    }

    // A reply the reading can use: true with the reply, true with null for a 404 that means none, false (with a gap) otherwise.
    private bool Usable(string source, Result<GitHubReply> sent, bool missingIsEmpty, out GitHubReply? reply)
    {
        reply = null;
        (ObservationGapKind? Kind, string Detail) verdict = sent switch
        {
            { IsError: true } => (sent.Error.Code == ForgeErrors.RateLimited.Code ? ObservationGapKind.RateLimited : ObservationGapKind.Unavailable, sent.Error.Code),
            { Value.Throttled: true } => (ObservationGapKind.RateLimited, "the forge throttled the reading; it stopped here"),
            { Value.Status: >= 500 } => (ObservationGapKind.Unavailable, Inv.S($"the forge answered {sent.Value.Status}")),
            { Value.Status: 404 } when missingIsEmpty => (null, string.Empty),
            { Value.Ok: false } => (ObservationGapKind.Refused, Inv.S($"the forge refused the read ({sent.Value.Status})")),
            _ => (null, string.Empty),
        };
        if (verdict.Kind is { } gap)
        {
            Stop(gap, sent);
            Add(gap, source, verdict.Detail);
            return false;
        }

        reply = sent.Value.Ok ? sent.Value : null;
        return true;
    }

    private void Stop(ObservationGapKind gap, Result<GitHubReply> sent)
    {
        if (gap == ObservationGapKind.RateLimited)
        {
            _stopped = true;
            _retryAfter = sent.IsSuccess ? sent.Value.RetryAfter : null;
        }
    }

    /// <summary>One list being paged.</summary>
    private sealed class PageWalk(string source, string? arrayProperty, bool missingIsEmpty, Uri first)
    {
        internal string Source { get; } = source;

        internal string? ArrayProperty { get; } = arrayProperty;

        // why: a 404 means "none" (statuses) only as the first answer; after a page with a next link it means the list broke mid-read
        internal bool MissingIsEmptyOn(int page) => missingIsEmpty && page == 1;

        internal Uri? Url { get; set; } = first;

        internal HashSet<string> Seen { get; } = new(StringComparer.Ordinal) { first.AbsoluteUri };

        internal List<JsonElement> Items { get; } = [];

        internal long? Total { get; set; }

        /// <summary>Whether the last page was read with no next page left.</summary>
        internal bool Finished { get; set; }
    }
}
