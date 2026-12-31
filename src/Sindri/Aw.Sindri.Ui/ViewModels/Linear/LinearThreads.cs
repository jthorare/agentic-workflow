using Aw.Sindri.Contracts.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// Builds an issue's threads from its comments' parent ids (boards spec D5). A comment with no parent starts a thread; a reply joins the thread of the
/// comment its parent chain ends at, so a reply to a reply sits in the same thread. Replies whose first comment was not read (the read holds the newest 50)
/// form a thread with no head, and a reply there is still sent with the right parent. Threads are newest first by their first comment, replies oldest first.
/// </summary>
internal static class LinearThreads
{
    /// <summary>Groups comments into threads.</summary>
    /// <param name="comments">The comments, in any order; the same id twice counts once.</param>
    /// <returns>The threads, newest first.</returns>
    internal static IReadOnlyList<LinearThread> Build(IReadOnlyList<LinearComment> comments)
    {
        var byId = new Dictionary<string, LinearComment>(StringComparer.Ordinal);
        foreach (var comment in comments)
        {
            _ = byId.TryAdd(comment.Id, comment);
        }

        return [.. byId.Values
            .GroupBy(c => Root(c, byId), StringComparer.Ordinal)
            .Select(g => Thread(g.Key, [.. g], byId))
            .OrderByDescending(Started)
            .ThenBy(t => t.RootId, StringComparer.Ordinal)];
    }

    // Follows the parent ids up to a comment with none, or to an id that was not read. A chain that comes back on itself (bad data) stops at the comment it started from.
    private static string Root(LinearComment comment, Dictionary<string, LinearComment> byId)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { comment.Id };
        var at = comment;
        while (at.ParentId is { Length: > 0 } parent)
        {
            if (!seen.Add(parent))
            {
                return comment.Id;
            }

            if (!byId.TryGetValue(parent, out var above))
            {
                return parent;
            }

            at = above;
        }

        return at.Id;
    }

    private static LinearThread Thread(string root, List<LinearComment> members, Dictionary<string, LinearComment> byId)
    {
        var head = byId.GetValueOrDefault(root);
        return new LinearThread(root, head, [.. members.Where(c => !ReferenceEquals(c, head)).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id, StringComparer.Ordinal)]);
    }

    // When a thread began: its first comment's time, or its oldest known reply's when the first comment was not read.
    private static DateTimeOffset Started(LinearThread thread) => thread.Head?.CreatedAt ?? thread.Replies[0].CreatedAt;
}
