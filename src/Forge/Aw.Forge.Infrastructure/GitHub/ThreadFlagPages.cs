using System.Text.Json;
using Aw.Forge.Core.Refs;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>
/// The review-thread flags of a pull request, read through GraphQL 100 threads a page. The strict observation
/// (GitHubObservation.Threads.cs) and the thread list (GitHubForge.Threads.cs) both page with it: one query and one cursor
/// rule. Each caller decides what an early stop means: a gap for the observation, an error for the list.
/// </summary>
internal static class ThreadFlagPages
{
    internal const string Query =
        "query($o:String!,$r:String!,$n:Int!,$c:String){repository(owner:$o,name:$r){pullRequest(number:$n){reviewThreads(first:100,after:$c){totalCount pageInfo{hasNextPage endCursor} nodes{isResolved isOutdated comments(first:1){nodes{databaseId}}}}}}}";

    /// <summary>How one page left the walk.</summary>
    internal enum Step
    {
        /// <summary>Another page follows; the walk holds its cursor.</summary>
        Next = 0,

        /// <summary>This was the last page.</summary>
        Done = 1,

        /// <summary>The page named a next page with no cursor, or with one already used: following it would never end.</summary>
        BadCursor = 2,

        /// <summary>Pages are left past the limit.</summary>
        PageLimit = 3,
    }

    /// <summary>The request body for the page after <paramref name="cursor"/> (null for the first).</summary>
    internal static byte[] Body(ForgeRef pull, string? cursor) => J.Object(w =>
    {
        w.WriteString("query", Query);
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

    /// <summary>The thread connection of an answer, or null when it holds no thread list.</summary>
    internal static JsonElement? Connection(JsonElement body)
    {
        var connection = body.At("data")?.At("repository")?.At("pullRequest")?.At("reviewThreads");
        return connection?.At("nodes") is { ValueKind: JsonValueKind.Array } ? connection : null;
    }

    /// <summary>Records the page's total and moves the walk to the next page, or ends it.</summary>
    /// <param name="walk">The walk; <see cref="Walk.Done"/> or <see cref="Walk.Stopped"/> is set when it ends.</param>
    /// <param name="connection">The page's connection, from <see cref="Connection"/>.</param>
    /// <param name="page">The 1-based page just read.</param>
    /// <param name="pageLimit">The most pages one walk may take.</param>
    internal static Step Advance(Walk walk, JsonElement connection, int page, int pageLimit)
    {
        walk.Total = connection.At("totalCount") is { ValueKind: JsonValueKind.Number } t ? (int)t.GetInt64() : walk.Total;
        var info = connection.At("pageInfo") ?? default;
        if (!info.Flag("hasNextPage"))
        {
            walk.Done = true;
            return Step.Done;
        }

        var end = info.Str("endCursor");
        if (end.Length == 0 || !walk.Cursors.Add(end))
        {
            walk.Stopped = true;
            return Step.BadCursor;
        }

        if (page >= pageLimit)
        {
            walk.Stopped = true;
            return Step.PageLimit;
        }

        walk.Cursor = end;
        return Step.Next;
    }

    /// <summary>The thread connection being paged.</summary>
    internal sealed class Walk
    {
        internal Dictionary<long, (bool Resolved, bool Outdated)> Flags { get; } = [];

        internal HashSet<string> Cursors { get; } = new(StringComparer.Ordinal);

        /// <summary>The cursor the next request sends; null for the first page.</summary>
        internal string? Cursor { get; set; }

        /// <summary>The thread count the forge reported on the last page read.</summary>
        internal int? Total { get; set; }

        /// <summary>The thread nodes read so far, with or without a usable flag.</summary>
        internal int Nodes { get; set; }

        internal bool Done { get; set; }

        /// <summary>Whether the walk ended early; <see cref="Done"/> stays false, so no count check runs.</summary>
        internal bool Stopped { get; set; }
    }
}
