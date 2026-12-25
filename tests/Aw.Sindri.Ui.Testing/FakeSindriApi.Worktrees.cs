using Aw.Kernel;
using Aw.Sindri.Ui.Api.Worktrees;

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

    /// <summary>Trees an applied sweep leaves, each with the skip it answers for them.</summary>
    public IReadOnlyList<SweepSkipView> SweepSkips { get; set; } = [];

    /// <summary>The ids the last applied sweep was limited to; null when it named none.</summary>
    public IReadOnlyList<string>? SweptIds { get; private set; }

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

    public async Task<Result<SweepWorktreesResult>> SweepWorktrees(Uri api, bool apply, IReadOnlyList<string>? ids, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _worktreeCalls.Add(apply ? "sweep apply" : "sweep dry");
        }

        if (SweepGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (NotReceived<SweepWorktreesResult>(api) is { } unanswered)
        {
            return unanswered;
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

            SweptIds = ids;
            _ = _worktrees.RemoveAll(static w => w is { Tracked: true, Missing: true });   // the server drops the records whose folder is gone
            return ApplySweep(ids is null ? reclaimable : [.. reclaimable.Where(w => ids.Contains(w.WorktreeId, StringComparer.Ordinal))]);
        }
    }

    private SweepWorktreesResult ApplySweep(List<WorktreeView> asked)
    {
        var skipped = asked
            .Where(w => SweepKeeps.Contains(w.WorktreeId, StringComparer.Ordinal))
            .Select(static w => new SweepSkipView(w.WorktreeId!, "SND-WT-004", w.Path + " has changes and was left as it is"))
            .Concat(SweepSkips.Where(s => asked.Exists(w => string.Equals(w.WorktreeId, s.WorktreeId, StringComparison.Ordinal))))
            .ToList();
        var gone = asked.Where(w => !skipped.Exists(s => string.Equals(s.WorktreeId, w.WorktreeId, StringComparison.Ordinal))).ToList();
        _ = _worktrees.RemoveAll(gone.Contains);
        return new SweepWorktreesResult(Applied: true, gone, skipped);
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

        if (NotReceived<RemovedWorktree>(api) is { } unanswered)
        {
            return unanswered;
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
