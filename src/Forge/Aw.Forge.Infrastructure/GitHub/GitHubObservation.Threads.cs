using System.Text.Json;
using Aw.Forge.Core.Pulls;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The thread flags (GraphQL, paged by cursor) and the threads they key: inline root comments joined to their flags.</summary>
internal sealed partial class GitHubObservation
{
    private async ValueTask<(Dictionary<long, (bool Resolved, bool Outdated)> Flags, int? Total)> ThreadFlags(CancellationToken cancellationToken)
    {
        var walk = new ThreadFlagPages.Walk();
        for (var page = 1; !_stopped && !walk.Done && !walk.Stopped; page++)
        {
            var sent = await api.StrictQuery(pull.Host, ThreadFlagPages.Body(pull, walk.Cursor), cancellationToken).ConfigureAwait(false);
            ThreadPage(walk, page, sent);
        }

        if (walk.Done && walk.Total is { } expected && expected != walk.Flags.Count)
        {
            Add(ObservationGapKind.CountMismatch, "threads", Inv.S($"read {walk.Flags.Count} of the {expected} threads the forge reported"));
        }

        return (walk.Flags, walk.Total);
    }

    private void ThreadPage(ThreadFlagPages.Walk walk, int page, Result<GitHubReply> sent)
    {
        if (!Usable("threads", sent, missingIsEmpty: false, out var reply) || reply is null || Connection(reply, page) is not { } connection)
        {
            walk.Stopped = true;
            return;
        }

        AddFlags(connection.At("nodes") ?? default, page, walk.Flags);
        var step = ThreadFlagPages.Advance(walk, connection, page, PageLimit);
        if (step == ThreadFlagPages.Step.BadCursor)
        {
            Add(ObservationGapKind.RepeatedCursor, "threads", Inv.S($"page {page} had a next page but a missing or repeated cursor"));
        }
        else if (step == ThreadFlagPages.Step.PageLimit)
        {
            Add(ObservationGapKind.PageLimit, "threads", Inv.S($"reached the {PageLimit}-page limit with pages left"));
        }
    }

    private JsonElement? Connection(GitHubReply reply, int page)
    {
        if (reply.Body.At("errors") is not null)
        {
            Add(ObservationGapKind.PartialGraphQl, "threads", Inv.S($"page {page} carried GraphQL errors"));
            return null;
        }

        if (ThreadFlagPages.Connection(reply.Body) is not { } connection)
        {
            Add(ObservationGapKind.MalformedList, "threads", Inv.S($"page {page} had no thread list"));
            return null;
        }

        return connection;
    }

    private void AddFlags(JsonElement nodes, int page, Dictionary<long, (bool Resolved, bool Outdated)> flags)
    {
        foreach (var node in nodes.Items())
        {
            var root = (node.At("comments")?.At("nodes") ?? default).Items().FirstOrDefault().Long("databaseId");
            if (root == 0 || !IsBool(node, "isResolved") || !IsBool(node, "isOutdated"))
            {
                Add(ObservationGapKind.MissingFlag, "threads", Inv.S($"a thread on page {page} had no root comment or flag"));
                continue;
            }

            flags[root] = (node.Flag("isResolved"), node.Flag("isOutdated"));
        }
    }

    private static bool IsBool(JsonElement node, string name) => node.At(name) is { ValueKind: JsonValueKind.True or JsonValueKind.False };

    private List<ObservedThread> Threads(List<JsonElement> inline, Dictionary<long, (bool Resolved, bool Outdated)> flags)
    {
        var replies = inline.Where(c => c.At("in_reply_to_id") is not null).ToLookup(c => c.Long("in_reply_to_id"));
        var roots = inline.Where(c => c.At("in_reply_to_id") is null).ToList();
        var threads = new List<ObservedThread>();
        foreach (var root in roots)
        {
            if (flags.TryGetValue(root.Long("id"), out var flag))
            {
                threads.Add(ObservationParts.Thread(root, flag, [.. replies[root.Long("id")].Select(r => r.Long("id"))]));
            }
        }

        var listsComplete = !_stopped && !_gaps.Exists(g => string.Equals(g.Source, "threads", StringComparison.Ordinal) || string.Equals(g.Source, "inline-comments", StringComparison.Ordinal));
        if (listsComplete && (threads.Count != roots.Count || threads.Count != flags.Count))
        {
            Add(ObservationGapKind.MissingFlag, "threads", Inv.S($"{roots.Count} root comments and {flags.Count} thread flags don't pair up"));
        }

        return [.. threads.OrderBy(t => t.CreatedAt).ThenBy(t => t.RootId)];
    }
}
