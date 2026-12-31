namespace Aw.Sindri.Contracts.Boards;

/// <summary>A parent card's subtasks.</summary>
/// <param name="Done">How many are completed.</param>
/// <param name="Total">How many count.</param>
/// <param name="Children">All of them, the canceled too.</param>
/// <param name="SyncedAt">When Linear was last read.</param>
public sealed record BoardSubtasksView(int Done, int Total, IReadOnlyList<BoardSubtaskView> Children, DateTimeOffset? SyncedAt = null);
