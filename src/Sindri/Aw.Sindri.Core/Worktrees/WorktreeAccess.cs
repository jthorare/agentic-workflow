using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// What the four worktree services share: who is calling, which profile repo a call is about, and whether the caller may touch a tracked worktree. A person (CLI or app) may touch any; a session only a worktree
/// of the repo its X-Sindri-Repo names that it made itself (same actor).
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="approvals">The live profile, for the repos.</param>
public sealed class WorktreeAccess(ICallerContextAccessor callers, IApprovedProfile approvals)
{
    /// <summary>The call's caller; a call with none, or a service caller, is refused.</summary>
    /// <returns>The caller, or SND-AUTH-002.</returns>
    public Result<CallerContext> Caller() =>
        callers.Current is { Class: CallerClass.Human or CallerClass.Session } caller
            ? caller
            : SindriErrors.AuthRefused.With("a worktree call needs a person or a session as the caller");

    /// <summary>The repo a call is about: the request's, else the caller's X-Sindri-Repo.</summary>
    /// <param name="requested">The --repo, or null.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>The repo's name and main checkout; SND-INVALID-INPUT when none is named or the profile lacks it; SND-AUTH-002 when a session names a repo other than its own.</returns>
    public async ValueTask<Result<(string Name, string Root)>> Repo(string? requested, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var name = string.IsNullOrWhiteSpace(requested) ? caller.Repo?.Value : requested;
        if (name is null)
        {
            return SindriErrors.InvalidInput.With("name the repo with --repo (or run it inside a repo of the profile)");
        }

        if (caller.Class == CallerClass.Session && caller.Repo is { } own && !string.Equals(own.Value, name, StringComparison.Ordinal))
        {
            return SindriErrors.AuthRefused.With($"a session works on its own repo ({own.Value}), not {name}");
        }

        var entry = await Entry(name, cancellationToken).ConfigureAwait(false);
        return entry is null ? SindriErrors.InvalidInput.With($"{name} is not a repo of the profile") : (entry.Name, entry.Path);
    }

    private async ValueTask<RepoEntry?> Entry(string name, CancellationToken cancellationToken)
    {
        var profile = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return profile.IsSuccess ? profile.Value?.Profile.Repos?.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal)) : null;
    }

    /// <summary>Whether <paramref name="caller"/> may release or remove <paramref name="worktree"/>.</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="caller">The caller.</param>
    /// <returns>Null when allowed, else SND-AUTH-002.</returns>
    public static Error? MayTouch(ManagedWorktree worktree, CallerContext caller)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(caller);
        if (caller.Class == CallerClass.Human)
        {
            return null;
        }

        if (caller.Repo is not { } own || !string.Equals(own.Value, worktree.Repo, StringComparison.Ordinal))
        {
            return SindriErrors.AuthRefused.With($"a session may release only worktrees of its own repo, and {worktree.Ref} is of {worktree.Repo}");
        }

        return string.Equals(worktree.Owner, caller.Actor, StringComparison.Ordinal)
            ? null
            : SindriErrors.AuthRefused.With($"{worktree.Ref} was made by {worktree.Owner}; a session releases only its own");
    }

    /// <summary>The view of a tracked worktree.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="state">What the disk says.</param>
    /// <returns>The view.</returns>
    public static WorktreeView View(ManagedWorktree worktree, WorktreeState state)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(state);
        return new WorktreeView(WorktreeId.From(worktree.Ref), worktree.Path, worktree.Repo, worktree.Branch, worktree.Strategy, state.Reclaimable, Tracked: true, state.Dirty, state.Merged, state.Missing, worktree.Owner, worktree.BaseCommit, NotRead: state.NotRead);
    }
}
