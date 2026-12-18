using System.Text.Json;
using Aw.Forge.Core.Pulls;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The thread flags (GraphQL, paged by cursor) and the threads they key: inline root comments joined to their flags.</summary>
internal sealed partial class GitHubObservation
{
    private const string ThreadsQuery =
        "query($o:String!,$r:String!,$n:Int!,$c:String){repository(owner:$o,name:$r){pullRequest(number:$n){reviewThreads(first:100,after:$c){totalCount pageInfo{hasNextPage endCursor} nodes{isResolved isOutdated comments(first:1){nodes{databaseId}}}}}}}";

    private async ValueTask<(Dictionary<long, (bool Resolved, bool Outdated)> Flags, int? Total)> ThreadFlags(CancellationToken cancellationToken)
    {
        var walk = new CursorWalk();
        for (var page = 1; !_stopped && !walk.Done && !walk.Stopped; page++)
        {
            var sent = await api.StrictQuery(pull.Host, QueryBody(walk.Cursor), cancellationToken).ConfigureAwait(false);
            ThreadPage(walk, page, sent);
        }

        if (walk.Done && walk.Total is { } expected && expected != walk.Flags.Count)
        {
            Add(ObservationGapKind.CountMismatch, "threads", Inv.S($"read {walk.Flags.Count} of the {expected} threads the forge reported"));
        }

        return (walk.Flags, walk.Total);
    }

    private void ThreadPage(CursorWalk walk, int page, Result<GitHubReply> sent)
    {
        if (!Usable("threads", sent, missingIsEmpty: false, out var reply) || reply is null || Connection(reply, page) is not { } connection)
        {
            walk.Stopped = true;
            return;
        }

        walk.Total = connection.At("totalCount") is { ValueKind: JsonValueKind.Number } t ? (int)t.GetInt64() : walk.Total;
        AddFlags(connection.At("nodes") ?? default, page, walk.Flags);
        Advance(walk, connection.At("pageInfo") ?? default, page);
    }

    private byte[] QueryBody(string? cursor) => J.Object(w =>
    {
        w.WriteString("query", ThreadsQuery);
        w.WriteStartObject("variables");
        w.WriteString("o", pull.Owner);
        w.WriteString("r", pull.Repo);
        w.WriteNumber("n", pull.Number);
        if (cursor is null)
        {
            w.WriteNull("c");
        }
        else
        {
            w.WriteString("c", cursor);
        }

        w.WriteEndObject();
    });

    private JsonElement? Connection(GitHubReply reply, int page)
    {
        if (reply.Body.At("errors") is not null)
        {
            Add(ObservationGapKind.PartialGraphQl, "threads", Inv.S($"page {page} carried GraphQL errors"));
            return null;
        }

        var connection = reply.Body.At("data")?.At("repository")?.At("pullRequest")?.At("reviewThreads");
        if (connection?.At("nodes") is not { ValueKind: JsonValueKind.Array })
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

    private void Advance(CursorWalk walk, JsonElement info, int page)
    {
        if (!info.Flag("hasNextPage"))
        {
            walk.Done = true;
            return;
        }

        var end = info.Str("endCursor");
        if (end.Length == 0 || !walk.Cursors.Add(end))
        {
            Add(ObservationGapKind.RepeatedCursor, "threads", Inv.S($"page {page} had a next page but a missing or repeated cursor"));
            walk.Stopped = true;
        }
        else if (page >= PageLimit)
        {
            Add(ObservationGapKind.PageLimit, "threads", Inv.S($"reached the {PageLimit}-page limit with pages left"));
            walk.Stopped = true;
        }
        else
        {
            walk.Cursor = end;
        }
    }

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

    /// <summary>The thread connection being paged.</summary>
    private sealed class CursorWalk
    {
        internal Dictionary<long, (bool Resolved, bool Outdated)> Flags { get; } = [];

        internal HashSet<string> Cursors { get; } = new(StringComparer.Ordinal);

        internal string? Cursor { get; set; }

        internal int? Total { get; set; }

        internal bool Done { get; set; }

        /// <summary>Whether a gap ended the walk early; <see cref="Done"/> stays false, so no count check runs.</summary>
        internal bool Stopped { get; set; }
    }
}
