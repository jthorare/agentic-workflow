using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A parent card's subtasks and how many of them are done; canceled and duplicate ones are listed and not counted.</summary>
/// <param name="Done">How many are completed.</param>
/// <param name="Total">How many count.</param>
/// <param name="Children">The done ones first, then the started, the others, and the canceled and duplicate ones.</param>
/// <param name="SyncedAt">When Linear was last read; null when nothing says so.</param>
public sealed record BoardSubtasks(
    int Done,
    int Total,
    IReadOnlyList<BoardSubtask> Children,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? SyncedAt);
