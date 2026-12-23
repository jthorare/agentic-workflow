using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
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

    /// <summary>
    /// Waits for a remove git is doing, until it ends or the process stops. A stop answers the caller and leaves git to its end: a git that is killed while it deletes leaves a folder without '.git' that
    /// nothing can check (issue 5497), and one that goes on leaves no folder, so the next remove only drops the record.
    /// </summary>
    /// <param name="deleting">The running remove; give it no token that ends with a caller or a stop.</param>
    /// <param name="path">The folder, for the message.</param>
    /// <param name="stopping">The process's stop (<see cref="ICommandGate.Stopping"/>).</param>
    /// <returns>What the remove answered, or SND-API-009 when the process stops first.</returns>
    public static async ValueTask<Result<Unit>> UntilStop(ValueTask<Result<Unit>> deleting, string path, CancellationToken stopping)
    {
        var git = deleting.AsTask();
        try
        {
            return await git.WaitAsync(stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested && !git.IsCanceled)
        {
            return SindriErrors.CommandBusy.With($"the process is stopping while git deletes {path}: git goes on by itself; after the next start, remove the worktree again to drop its record");
        }
    }

    /// <summary>Since when the worktree is being removed.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    /// <returns>The time its remove marked it, or null when none runs.</returns>
    public DateTimeOffset? Since(WorktreeId worktreeId) => _running.TryGetValue(worktreeId, out var since) ? since : null;
}
