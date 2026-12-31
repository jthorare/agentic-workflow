using Aw.Kernel;
using Aw.Sindri.Contracts.Worktrees;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The worktree calls of the fake: settable rows and cap, a sweep that lists (dry run) or removes the reclaimable ones, a remove that works or is refused; each call recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<WorktreeView> _worktrees = [];
    private readonly List<string> _worktreeCalls = [];

    /// <summary>The cap ListWorktrees answers; null serves none.</summary>
    public int? WorktreeCap { get; set; }

    /// <summary>When set, ListWorktrees answers this error.</summary>
    public Error? ListWorktreesError { get; set; }

    /// <summary>When set, ListWorktrees waits for it before it answers (the read stays pending).</summary>
    public TaskCompletionSource? ListWorktreesGate { get; set; }

    /// <summary>When set, SweepWorktrees answers this refusal (the rows stay).</summary>
    public Error? SweepWorktreesError { get; set; }

    /// <summary>When set, SweepWorktrees records its call and then waits for it (the call stays in flight).</summary>
    public TaskCompletionSource? SweepGate { get; set; }

    /// <summary>The ids an applied sweep keeps as dirty (SND-WT-004) instead of removing.</summary>
    public IReadOnlyList<string> SweepKeeps { get; set; } = [];

    /// <summary>When set, RemoveWorktree answers this refusal (the row stays).</summary>
    public Error? RemoveWorktreeError { get; set; }

    /// <summary>When set, RemoveWorktree records its call and then waits for it (the remove stays in flight).</summary>
    public TaskCompletionSource? RemoveWorktreeGate { get; set; }

    /// <summary>Every worktree call, as 'list', 'sweep dry', 'sweep apply' or 'remove id'.</summary>
    public IReadOnlyList<string> WorktreeCallLog { get { lock (_gate) { return [.. _worktreeCalls]; } } }

    /// <summary>Makes the worktrees exist, replacing the ones there.</summary>
    /// <param name="worktrees">The worktrees.</param>
    public void SeedWorktrees(params WorktreeView[] worktrees)
    {
        ArgumentNullException.ThrowIfNull(worktrees);
        lock (_gate)
        {
            _worktrees.Clear();
            _worktrees.AddRange(worktrees);
        }
    }

    public async Task<Result<WorktreeList>> ListWorktrees(Uri api, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _worktreeCalls.Add("list");
        }

        if (ListWorktreesGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (ListWorktreesError is { } failed)
        {
            return failed;
        }

        if (NotReceived<WorktreeList>(api) is { } unanswered)
        {
            return unanswered;
        }

        lock (_gate)
        {
            return new WorktreeList([.. _worktrees], WorktreeCap);
        }
    }

    /// <summary>What a fresh read of a repo answers instead of the listed rows; null answers the listed rows.</summary>
    public IReadOnlyList<WorktreeView>? FreshWorktrees { get; set; }

    /// <summary>When set, ReadWorktrees answers this error.</summary>
    public Error? ReadWorktreesError { get; set; }

    /// <summary>When set, ReadWorktrees waits for it before it answers.</summary>
    public TaskCompletionSource? ReadWorktreesGate { get; set; }

    public async Task<Result<WorktreeList>> ReadWorktrees(Uri api, string repo, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _worktreeCalls.Add("read " + repo);
        }

        if (ReadWorktreesGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            Result<WorktreeList> answer = ReadWorktreesError is { } failed ? failed : new WorktreeList([.. FreshWorktrees ?? _worktrees], WorktreeCap);
            return answer;
        }
    }

    public async Task<Result<SweepWorktreesResult>> SweepWorktrees(Uri api, bool apply, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _worktreeCalls.Add(apply ? "sweep apply" : "sweep dry");
        }

        if (SweepGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (SweepWorktreesError is { } refused)
            {
                return refused;
            }

            var reclaimable = _worktrees.Where(static w => w is { Tracked: true, Reclaimable: true }).ToList();
            if (!apply)
            {
                return new SweepWorktreesResult(Applied: false, reclaimable, []);
            }

            var kept = reclaimable.Where(w => SweepKeeps.Contains(w.WorktreeId, StringComparer.Ordinal)).ToList();
            var gone = reclaimable.Except(kept).ToList();
            _ = _worktrees.RemoveAll(gone.Contains);
            return new SweepWorktreesResult(Applied: true, gone, [.. kept.Select(static w => new SweepSkipView(w.WorktreeId!, "SND-WT-004", w.Path + " has changes and was left as it is"))]);
        }
    }

    public async Task<Result<RemovedWorktree>> RemoveWorktree(Uri api, string worktreeId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _worktreeCalls.Add("remove " + worktreeId);
        }

        if (RemoveWorktreeGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (RemoveWorktreeError is { } refused)
            {
                return refused;
            }

            var at = _worktrees.FindIndex(w => string.Equals(w.WorktreeId, worktreeId, StringComparison.Ordinal));
            if (at < 0)
            {
                return new Error("SND-WT-006", ErrorKind.NotFound, worktreeId + " is not a tracked worktree");
            }

            var path = _worktrees[at].Path;
            _worktrees.RemoveAt(at);
            return new RemovedWorktree(worktreeId, path);
        }
    }
}
