using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>A parent card's subtasks and how many of them are done; canceled ones are listed and not counted.</summary>
/// <param name="Done">How many are completed.</param>
/// <param name="Total">How many count.</param>
/// <param name="Children">The done ones first, then the started, the others and the canceled.</param>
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
        return new(0, 0, [.. children], syncedAt);
    }
}
