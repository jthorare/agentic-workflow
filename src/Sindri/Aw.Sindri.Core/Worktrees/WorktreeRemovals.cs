using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// The tracked worktrees a remove is working on right now, by id (issue 5497). A remove marks its tree under the command gate, lets git delete it outside the gate and clears the mark when it ends,
/// however it ends. While a tree is marked, a second remove, a sweep and a create in its folder are refused. The marks live in memory only: a process that stops or dies takes them with it, so a
/// mark can never outlive the remove that set it, and the next remove decides from the disk.
/// </summary>
/// <param name="clock">Times the mark.</param>
public sealed class WorktreeRemovals(TimeProvider clock)
{
    private readonly ConcurrentDictionary<WorktreeId, DateTimeOffset> _running = new();

    /// <summary>Marks the worktree as being removed.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    /// <returns>False when a remove of it runs already.</returns>
    public bool TryBegin(WorktreeId worktreeId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return _running.TryAdd(worktreeId, clock.GetUtcNow());
    }

    /// <summary>Clears the mark.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    public void End(WorktreeId worktreeId) => _ = _running.TryRemove(worktreeId, out _);

    /// <summary>The refusal a second remove, a sweep and a create in the folder get while a remove of the worktree runs.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    /// <param name="since">When the running remove marked it.</param>
    /// <returns>SND-WT-007 with the id and the time.</returns>
    public static Error Busy(WorktreeId worktreeId, DateTimeOffset since) =>
        SindriErrors.WorktreeInUse.With(string.Create(CultureInfo.InvariantCulture, $"{worktreeId.Value} is being removed since {since.UtcDateTime:HH:mm:ss} UTC (git is deleting its folder); wait for that remove to end"));

    /// <summary>Since when the worktree is being removed.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    /// <returns>The time its remove marked it, or null when none runs.</returns>
    public DateTimeOffset? Since(WorktreeId worktreeId) => _running.TryGetValue(worktreeId, out var since) ? since : null;
}
