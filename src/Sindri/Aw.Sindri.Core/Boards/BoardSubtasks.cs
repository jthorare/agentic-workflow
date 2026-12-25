using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>A parent card's subtasks and how many of them are done; canceled and duplicate ones are listed and not counted.</summary>
/// <param name="Done">How many are completed.</param>
/// <param name="Total">How many count.</param>
/// <param name="Children">The done ones first, then the started, the others, and the canceled and duplicate ones.</param>
/// <param name="SyncedAt">When Linear was last read; null when nothing says so.</param>
public sealed record BoardSubtasks(
    int Done,
    int Total,
    IReadOnlyList<BoardSubtask> Children,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? SyncedAt)
{
    /// <summary>Counts and orders <paramref name="children"/>.</summary>
    /// <param name="children">The subtasks.</param>
    /// <param name="syncedAt">When Linear was last read.</param>
    /// <returns>The count with its list.</returns>
    public static BoardSubtasks Of(IEnumerable<BoardSubtask> children, DateTimeOffset? syncedAt)
    {
        ArgumentNullException.ThrowIfNull(children);
        BoardSubtask[] ordered = [.. children.OrderBy(Rank).ThenBy(static c => c.IssueKey, StringComparer.Ordinal)];
        return new(ordered.Count(static c => Is(c, "completed")), ordered.Count(static c => !Dropped(c)), ordered, syncedAt);
    }

    private static int Rank(BoardSubtask child) => Is(child, "completed") ? 0 : Is(child, "started") ? 1 : Dropped(child) ? 3 : 2;

    private static bool Dropped(BoardSubtask child) => Is(child, "canceled") || Is(child, "duplicate");

    private static bool Is(BoardSubtask child, string stateType) => string.Equals(child.StateType, stateType, StringComparison.Ordinal);
}
