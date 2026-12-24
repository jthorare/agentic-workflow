namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The order of the repo headings in the Reviews queue: the viewer's own order first, the repos they never placed after it from A to Z. The moves (to top, up, down, onto another heading) work on the
/// arranged list and return the whole new order, which the page keeps in the preferences. Presentation only: no PR is read or changed.
/// </summary>
internal static class ReviewRepoOrder
{
    /// <summary>The repos in the viewer's order, then the others A to Z.</summary>
    /// <param name="repos">The repos that have a PR in the list.</param>
    /// <param name="saved">The order the viewer kept; entries with no PR now are skipped, not forgotten.</param>
    /// <returns>Each repo once.</returns>
    internal static IReadOnlyList<string> Arrange(IEnumerable<string> repos, IReadOnlyList<string> saved)
    {
        var present = new HashSet<string>(repos, StringComparer.Ordinal);
        var placed = saved.Where(present.Contains).Distinct(StringComparer.Ordinal).ToList();
        var rest = present.Except(placed, StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(static r => r, StringComparer.Ordinal);
        return [.. placed, .. rest];
    }

    /// <summary>The order to keep: the arranged repos, then the entries of the old order that have no PR now (so a repo that comes back finds its place).</summary>
    /// <param name="arranged">The repos shown, in order.</param>
    /// <param name="saved">The order kept so far.</param>
    /// <returns>The new order.</returns>
    internal static IReadOnlyList<string> Keep(IReadOnlyList<string> arranged, IReadOnlyList<string> saved) =>
        [.. arranged, .. saved.Where(s => !arranged.Contains(s, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal)];

    /// <summary>Puts the moved repos into the slots the same repos held in the whole order, so repos that only another board shows keep their place.</summary>
    /// <param name="whole">The order of every repo on both boards.</param>
    /// <param name="moved">The repos of one board, in their new order.</param>
    /// <returns>The whole order with only those slots rearranged.</returns>
    internal static IReadOnlyList<string> Place(IReadOnlyList<string> whole, IReadOnlyList<string> moved)
    {
        var inMoved = new HashSet<string>(moved, StringComparer.Ordinal);
        var result = whole.ToList();
        var next = 0;
        for (var i = 0; i < result.Count && next < moved.Count; i++)
        {
            if (inMoved.Contains(result[i]))
            {
                result[i] = moved[next++];
            }
        }

        return result;
    }

    /// <summary>Puts <paramref name="repo"/> first.</summary>
    /// <param name="arranged">The repos in order.</param>
    /// <param name="repo">The repo to move.</param>
    /// <returns>The new order; the same when the repo is not in the list.</returns>
    internal static IReadOnlyList<string> ToTop(IReadOnlyList<string> arranged, string repo) =>
        arranged.Contains(repo, StringComparer.Ordinal) ? [repo, .. arranged.Where(r => !string.Equals(r, repo, StringComparison.Ordinal))] : arranged;

    /// <summary>Swaps <paramref name="repo"/> with the nearest repo above it that shows (a hidden repo stays where it is).</summary>
    /// <param name="arranged">The repos in order.</param>
    /// <param name="repo">The repo to move.</param>
    /// <param name="shown">Whether a repo shows in the queue.</param>
    /// <returns>The new order; the same when nothing shown is above.</returns>
    internal static IReadOnlyList<string> Up(IReadOnlyList<string> arranged, string repo, Func<string, bool> shown) => Step(arranged, repo, shown, direction: -1);

    /// <summary>Swaps <paramref name="repo"/> with the nearest repo below it that shows.</summary>
    /// <param name="arranged">The repos in order.</param>
    /// <param name="repo">The repo to move.</param>
    /// <param name="shown">Whether a repo shows in the queue.</param>
    /// <returns>The new order; the same when nothing shown is below.</returns>
    internal static IReadOnlyList<string> Down(IReadOnlyList<string> arranged, string repo, Func<string, bool> shown) => Step(arranged, repo, shown, direction: 1);

    /// <summary>Puts <paramref name="repo"/> where <paramref name="target"/> is: dragged up it lands above the target, dragged down it lands below it.</summary>
    /// <param name="arranged">The repos in order.</param>
    /// <param name="repo">The repo that was dragged.</param>
    /// <param name="target">The heading it was dropped on.</param>
    /// <returns>The new order; the same when either is not in the list or they are one repo.</returns>
    internal static IReadOnlyList<string> Onto(IReadOnlyList<string> arranged, string repo, string target)
    {
        var from = IndexOf(arranged, repo);
        var to = IndexOf(arranged, target);
        if (from < 0 || to < 0 || from == to)
        {
            return arranged;
        }

        var moved = arranged.ToList();
        moved.RemoveAt(from);
        moved.Insert(to, repo);
        return moved;
    }

    private static IReadOnlyList<string> Step(IReadOnlyList<string> arranged, string repo, Func<string, bool> shown, int direction)
    {
        var from = IndexOf(arranged, repo);
        if (from < 0)
        {
            return arranged;
        }

        for (var to = from + direction; to >= 0 && to < arranged.Count; to += direction)
        {
            if (shown(arranged[to]))
            {
                var moved = arranged.ToList();
                (moved[from], moved[to]) = (moved[to], moved[from]);
                return moved;
            }
        }

        return arranged;
    }

    private static int IndexOf(IReadOnlyList<string> list, string repo)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], repo, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
