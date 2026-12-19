using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>Finds the circle that a board's column bindings would close (issue 5567, SND-BOARD-008).</summary>
public static class BoardBindingCircles
{
    /// <summary>
    /// The circle of columns an enter binding would close (issue 5567): its outcome column leads, through the board's other active enter bindings, back to its own column, so with
    /// Auto-move on a card would go round and start a workflow at each stop. Paused and disabled bindings don't count; switching one back on checks again.
    /// </summary>
    /// <param name="bindings">The board's bindings.</param>
    /// <param name="self">The binding being saved or switched on; its stored row is left out.</param>
    /// <param name="column">Its column.</param>
    /// <param name="destination">Its outcome column.</param>
    /// <returns>The columns in order, starting and ending with <paramref name="column"/>; null when there is no circle.</returns>
    public static IReadOnlyList<string>? Find(IEnumerable<BoardBindingRow> bindings, BoardBindingId self, string column, string destination)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var next = bindings
            .Where(b => b.Id != self && b is { Paused: false, Disabled: false, OutcomeDestination.Length: > 0 } && string.Equals(b.Event, BoardBindingRules.EventEnter, StringComparison.Ordinal))
            .ToLookup(static b => b.Column, static b => b.OutcomeDestination ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var paths = new Queue<IReadOnlyList<string>>([[column, destination]]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { destination };
        while (paths.TryDequeue(out var path))
        {
            if (string.Equals(path[^1], column, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }

            foreach (var to in next[path[^1]].Where(seen.Add))
            {
                paths.Enqueue([.. path, to]);
            }
        }

        return null;
    }
}
