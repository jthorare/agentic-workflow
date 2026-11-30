using Aw.Kernel;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// Keeps one worktree from every sweep, and releases it (issue 4604). A keep is "git worktree lock --reason", which rule 5 of
/// <see cref="WorktreeRules"/> already reads; a release is "git worktree unlock". Only a tree a sweep could remove is accepted:
/// a worktree of the team repo under an allowed root that is not the main worktree, the shared checkout or a gate tree.
/// </summary>
/// <param name="repo">The git calls.</param>
/// <param name="paths">Where the gate trees live; the home directory.</param>
/// <param name="files">Reads the repo's configured worktree root.</param>
public sealed class WorktreeKeeper(RepoCommands repo, MetaPaths paths, IWorktreeFiles files)
{
    /// <summary>
    /// Locks the worktree with a reason. A tree that is already locked is unlocked first, so the new reason replaces the old one.
    /// A tree already locked with this same reason is left as it is: no git call changes it.
    /// When the new lock fails after the unlock, the old lock is put back and the failure says so; when that fails too, the failure holds both git errors.
    /// </summary>
    /// <param name="team">The team config.</param>
    /// <param name="path">The worktree's directory.</param>
    /// <param name="reason">Why it is kept, on one line.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was there before, AW-META-029 when the path can't be kept, or git's error.</returns>
    public async ValueTask<Result<KeepOutcome>> Keep(TeamConfig team, string path, string reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(reason);
        var found = await Find(team, path, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var entry = found.Value;
        if (entry.Locked && string.Equals(entry.LockReason, reason, StringComparison.Ordinal))
        {
            // The tree is already kept for this reason: no unlock and no lock, so no sweep can run between the two.
            return new KeepOutcome(entry.Path, WasKept: true, entry.LockReason);
        }

        if (entry.Locked)
        {
            var unlocked = await repo.Git(team.Repo, "worktree", "unlock", entry.Path).ConfigureAwait(false);
            if (unlocked.IsError)
            {
                return unlocked.Error;
            }
        }

        var locked = await repo.Git(team.Repo, "worktree", "lock", "--reason", reason, entry.Path).ConfigureAwait(false);
        if (locked.IsError)
        {
            return entry.Locked ? await PutBack(team, entry, locked.Error).ConfigureAwait(false) : locked.Error;
        }

        return new KeepOutcome(entry.Path, entry.Locked, entry.LockReason);
    }

    // git has no call that swaps a lock's reason, so the old lock is gone when the new one fails. A tree with no lock is one a sweep
    // may take under a queued job: the old lock goes back (with its reason, or with none when it had none) and the failure stands.
    private async ValueTask<Error> PutBack(TeamConfig team, WorktreeEntry entry, Error failure)
    {
        string[] old = entry.LockReason is { } reason ? ["worktree", "lock", "--reason", reason, entry.Path] : ["worktree", "lock", entry.Path];
        var restored = await repo.Git(team.Repo, old).ConfigureAwait(false);
        return MetaErrors.CommandFailed.With(restored.IsError
            ? $"{failure.Message} (the old keep could not be put back either: {restored.Error.Message}; the tree is unlocked now: run aw-meta worktree-keep {entry.Path} --reason <text> again)"
            : $"{failure.Message} (the old keep is back)");
    }

    /// <summary>Unlocks the worktree. A tree that is not locked is left as it is.</summary>
    /// <param name="team">The team config.</param>
    /// <param name="path">The worktree's directory.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was there before, AW-META-029 when the path can't be kept, or git's error.</returns>
    public async ValueTask<Result<KeepOutcome>> Release(TeamConfig team, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(path);
        var found = await Find(team, path, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var entry = found.Value;
        var unlocked = entry.Locked ? await repo.Git(team.Repo, "worktree", "unlock", entry.Path).ConfigureAwait(false) : Results.Success(string.Empty);
        return unlocked.IsError ? unlocked.Error : new KeepOutcome(entry.Path, entry.Locked, entry.LockReason);
    }

    // The worktree git lists for the path, when it is one a sweep could remove.
    private async ValueTask<Result<WorktreeEntry>> Find(TeamConfig team, string path, CancellationToken cancellationToken)
    {
        var listed = await repo.WorktreeList(team.Repo).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var entries = PorcelainWorktrees.Parse(listed.Value);
        var entry = Match(entries, path) ?? await ByTopLevel(entries, path).ConfigureAwait(false);
        if (entry is null)
        {
            return MetaErrors.WorktreeNotKeepable.With($"{path} is not a worktree of {team.Repo} (aw-meta worktree-list shows them)");
        }

        var repoRoot = await RepoWorktreeRoot.ResolveOrNull(files, team.Repo, paths.Home, cancellationToken).ConfigureAwait(false);
        return Refusal(team, entry, repoRoot) is { } why ? MetaErrors.WorktreeNotKeepable.With($"{entry.Path} {why}") : entry;
    }

    private static WorktreeEntry? Match(IReadOnlyList<WorktreeEntry> entries, string path)
    {
        var normalized = WorktreeRoots.Normalize(path);
        return entries.FirstOrDefault(e => string.Equals(WorktreeRoots.Normalize(e.Path), normalized, StringComparison.Ordinal));
    }

    // A path git lists under another spelling (through a symlink, or a directory inside the tree): git names the tree's top level.
    private async ValueTask<WorktreeEntry?> ByTopLevel(IReadOnlyList<WorktreeEntry> entries, string path)
    {
        var top = await repo.Git(path, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        return top.IsError || top.Value.Length == 0 ? null : Match(entries, top.Value);
    }

    // Why no sweep would remove the tree anyway (rules 5 and 6), or that it is aw-meta's own; null when it can be kept.
    private string? Refusal(TeamConfig team, WorktreeEntry entry, string? repoRoot)
    {
        var normalized = WorktreeRoots.Normalize(entry.Path);
        if (entry.IsMain)
        {
            return "is the main worktree: no sweep removes it";
        }

        if (string.Equals(normalized, WorktreeRoots.Normalize(team.Repo), StringComparison.Ordinal))
        {
            return "is the team's shared checkout: no sweep removes it";
        }

        if (WorktreeRoots.Inside(WorktreeRoots.Normalize(paths.GatesDirectory), normalized))
        {
            return "is a gate tree: it is aw-meta's own";
        }

        return WorktreeRoots.Contains(team.Worktrees.EffectiveRoots(team.Repo, paths.GatesDirectory, paths.Home, repoRoot), entry.Path)
            ? null
            : "is outside the allowed worktree roots: no sweep removes it";
    }
}
