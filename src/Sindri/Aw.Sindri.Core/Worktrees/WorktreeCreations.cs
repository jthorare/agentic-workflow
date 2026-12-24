using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// The worktree folders a create is working on right now, by id (issue 5975). A create claims its folder under the command gate, lets git make the tree outside the gate and gives the claim back when
/// it ends, however it ends. While a folder is claimed, a second create of it waits for the first, a remove of it is refused, and it counts against the quotas. The claims live in memory only: a
/// process that stops or dies takes them with it, so a claim can never outlive the create that took it, and the next create decides from the disk.
/// </summary>
/// <param name="clock">Times the claim.</param>
public sealed class WorktreeCreations(TimeProvider clock)
{
    private readonly ConcurrentDictionary<WorktreeId, Claim> _running = new();

    /// <summary>Claims the folder for one create.</summary>
    /// <param name="worktreeId">The id of the folder.</param>
    /// <param name="repo">The profile's repo name.</param>
    /// <param name="owner">The caller's actor.</param>
    /// <param name="path">The folder.</param>
    /// <returns>False when a create works on it already.</returns>
    public bool TryBegin(WorktreeId worktreeId, string repo, string owner, string path)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return _running.TryAdd(worktreeId, new Claim(repo, owner, path, clock.GetUtcNow(), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)));
    }

    /// <summary>Gives the claim back and lets go whoever waits for it.</summary>
    /// <param name="worktreeId">The id of the folder.</param>
    public void End(WorktreeId worktreeId)
    {
        if (_running.TryRemove(worktreeId, out var claim))
        {
            _ = claim.Done.TrySetResult();
        }
    }

    /// <summary>Since when a create works on the folder.</summary>
    /// <param name="worktreeId">The id of the folder.</param>
    /// <returns>The time its create claimed it, or null when none runs.</returns>
    public DateTimeOffset? Since(WorktreeId worktreeId) => _running.TryGetValue(worktreeId, out var claim) ? claim.Since : null;

    /// <summary>Ends when the create that works on the folder ends; at once when none runs.</summary>
    /// <param name="worktreeId">The id of the folder.</param>
    /// <returns>The wait.</returns>
    public Task Ended(WorktreeId worktreeId) => _running.TryGetValue(worktreeId, out var claim) ? claim.Done.Task : Task.CompletedTask;

    /// <summary>The folders being made in a repo, for its quota.</summary>
    /// <param name="repo">The profile's repo name.</param>
    /// <returns>Their paths.</returns>
    public IReadOnlyList<string> PathsIn(string repo) => [.. _running.Values.Where(c => string.Equals(c.Repo, repo, StringComparison.Ordinal)).Select(static c => c.Path)];

    /// <summary>The folders being made for one caller, for its quota.</summary>
    /// <param name="owner">The caller's actor.</param>
    /// <returns>Their paths.</returns>
    public IReadOnlyList<string> PathsOf(string owner) => [.. _running.Values.Where(c => string.Equals(c.Owner, owner, StringComparison.Ordinal)).Select(static c => c.Path)];

    /// <summary>The refusal a remove gets, and a create that waited too long, while a create works on the folder.</summary>
    /// <param name="worktreeId">The id of the folder.</param>
    /// <param name="since">When the running create claimed it.</param>
    /// <returns>SND-WT-007 with the id and the time.</returns>
    public static Error Busy(WorktreeId worktreeId, DateTimeOffset since) =>
        SindriErrors.WorktreeInUse.With(string.Create(CultureInfo.InvariantCulture, $"{worktreeId.Value} is being created since {since.UtcDateTime:HH:mm:ss} UTC (git is making its folder); wait for that create to end"));

    private sealed record Claim(string Repo, string Owner, string Path, DateTimeOffset Since, TaskCompletionSource Done);
}
