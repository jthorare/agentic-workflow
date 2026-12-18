using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>In-memory fake for <see cref="IWorktreeRegistry"/> that mirrors 'FileWorktreeRegistry' across missing, valid, and damaged/unreadable states.</summary>
public sealed class FakeWorktreeRegistry(string path = "/fake/home/worktrees/registry.json") : IWorktreeRegistry
{
    private readonly List<ManagedWorktree> _held = [];
    private bool _missing = true;
    private string? _unusable;

    /// <summary>The registry path named in SND-WT-009 errors.</summary>
    public string Path { get; } = path;

    /// <summary>Marks the registry as present and adds <paramref name="items"/>.</summary>
    /// <param name="items">Worktrees to track.</param>
    public void Seed(params ManagedWorktree[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _missing = false;
        foreach (var item in items)
        {
            _ = _held.RemoveAll(w => string.Equals(w.Ref, item.Ref, StringComparison.Ordinal));
            _held.Add(item);
        }
    }

    /// <summary>Removes entries matching <paramref name="predicate"/> from a present registry without changing its missing/unusable state.</summary>
    /// <param name="predicate">Matches entries to remove.</param>
    public void Drop(Predicate<ManagedWorktree> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        _ = _held.RemoveAll(predicate);
    }

    /// <summary>Empties a present registry (so <see cref="Known"/> returns an empty list rather than null).</summary>
    public void Clear()
    {
        _missing = false;
        _held.Clear();
    }

    /// <summary>Simulates a damaged or unreadable registry file; prior entries stay preserved until <see cref="Restore"/> is called.</summary>
    /// <param name="reason">Failure detail.</param>
    public void Damage(string reason = "simulated damaged registry") => _unusable = reason;

    /// <summary>Clears a simulated damaged/unreadable state.</summary>
    public void Restore() => _unusable = null;

    public ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<ManagedWorktree>?>(_missing || _unusable is not null ? null : [.. _held]);

    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<ManagedWorktree>>(_missing || _unusable is not null ? [] : [.. _held]);

    public ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken) =>
        ValueTask.FromResult(_unusable is not null
            ? Results.Failure<IReadOnlyList<ManagedWorktree>>(UnusableError())
            : Results.Success<IReadOnlyList<ManagedWorktree>>(_missing ? [] : [.. _held]));

    public ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (_unusable is not null)
        {
            return ValueTask.FromResult<Result<Unit>>(UnusableError());
        }

        _missing = false;
        var at = _held.FindIndex(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        if (at >= 0)
        {
            _held[at] = worktree;
        }
        else
        {
            _held.Add(worktree);
        }

        return ValueTask.FromResult(Results.Ok());
    }

    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (_unusable is not null)
        {
            return ValueTask.FromResult<Result<Unit>>(UnusableError());
        }

        if (_missing)
        {
            return ValueTask.FromResult(Results.Ok());
        }

        _ = _held.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        return ValueTask.FromResult(Results.Ok());
    }

    private Error UnusableError() => SindriErrors.WorktreeRegistryUnusable.With($"The worktree registry '{Path}' is damaged and was left untouched: {_unusable}");
}
