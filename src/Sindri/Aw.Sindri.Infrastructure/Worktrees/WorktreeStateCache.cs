using System.Collections.Concurrent;
using System.Threading.Channels;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The worktree states in memory (issue 6005). Each tree and each repo's listing is queued at most once at a time.</summary>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="clock">The time of a read.</param>
internal sealed class WorktreeStateCache(IWorktreeInspector inspector, TimeProvider clock) : IWorktreeStates
{
    /// <summary>How long a read is served before the tree is read again.</summary>
    internal static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, (string Ref, WorktreeStateRead Read)> _states = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (IReadOnlyList<UntrackedWorktree> Trees, DateTimeOffset At)> _untracked = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _queued = new(StringComparer.Ordinal);
    private readonly Channel<(string Key, Func<CancellationToken, ValueTask> Read)> _wanted = Channel.CreateUnbounded<(string, Func<CancellationToken, ValueTask>)>();

    private long _writes;   // how many writes there were: a read that spans one is not kept

    public WorktreeStateRead? Read(ManagedWorktree worktree, string? mergedHead)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var held = _states.TryGetValue(worktree.Path, out var entry) && string.Equals(entry.Ref, worktree.Ref, StringComparison.Ordinal) ? entry.Read : null;   // a new tree in an old folder starts unread
        if (held is null || clock.GetUtcNow() - held.At >= Fresh)
        {
            Want("tree:" + worktree.Path, async token =>
            {
                var writes = Volatile.Read(ref _writes);
                var state = await WorktreeMergedHead.Inspect(inspector, worktree, mergedHead, token).ConfigureAwait(false);
                if (writes == Volatile.Read(ref _writes))
                {
                    Store(worktree, state);   // why the check: a write during the read makes what it saw old
                }
            });
        }

        return held;
    }

    public IReadOnlyList<UntrackedWorktree>? Untracked(string repoRoot, IReadOnlySet<string> tracked)
    {
        ArgumentNullException.ThrowIfNull(tracked);
        var found = _untracked.TryGetValue(repoRoot, out var held);
        if (!found || clock.GetUtcNow() - held.At >= Fresh)
        {
            Want("repo:" + repoRoot, async token =>
            {
                var writes = Volatile.Read(ref _writes);
                var trees = await inspector.Untracked(repoRoot, tracked, token).ConfigureAwait(false);
                if (writes == Volatile.Read(ref _writes))
                {
                    _untracked[repoRoot] = (trees, clock.GetUtcNow());
                }
            });
        }

        return found ? [.. held.Trees.Where(t => !tracked.Contains(t.Path) && inspector.FolderExists(t.Path))] : null;
    }

    public void Store(ManagedWorktree worktree, WorktreeState state)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        _states[worktree.Path] = (worktree.Ref, new WorktreeStateRead(state, clock.GetUtcNow()));
    }

    public void Forget(string repoRoot, string path)
    {
        _ = Interlocked.Increment(ref _writes);
        _ = _states.TryRemove(path, out _);
        _ = _untracked.TryRemove(repoRoot, out _);
    }

    public async ValueTask ReadNext(CancellationToken cancellationToken)
    {
        var (key, read) = await _wanted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await read(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _queued.TryRemove(key, out _);
        }
    }

    private void Want(string key, Func<CancellationToken, ValueTask> read)
    {
        if (_queued.TryAdd(key, value: true))
        {
            _ = _wanted.Writer.TryWrite((key, read));
        }
    }
}
