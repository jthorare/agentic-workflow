using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>
/// Makes a tracked worktree in the repo's one worktree root (D13). The branch passes the pure rules and git's own ref check; the folder is the sanitized branch under the root and must stay inside it once
/// links are resolved; the base is the repo's main branch as it is now (nothing is fetched). A session is held to 3 worktrees, any repo to 12; asking again for a worktree the caller already made returns it, whatever was committed in it since.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="worktrees">Makes the worktree through the profile's strategy.</param>
/// <param name="registry">Tracks it.</param>
/// <param name="inspector">The git ref check, the containment check and the state of a tree asked for again.</param>
/// <param name="clock">The time of the record.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
internal sealed class CreateWorktreeService(WorktreeAccess access, ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, TimeProvider clock, IWorktreeTracking tracking)
    : IService<CreateWorktreeRequest, WorktreeView>
{
    private static readonly string[] _bases = ["refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master", "HEAD"];   // why: full refs, so a local branch named 'origin/main' never stands in for the remote one

    private sealed record Spot(string Repo, string RepoRoot, string Path, string Ref);

    public async ValueTask<Result<WorktreeView>> Handle(CreateWorktreeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        var repo = await access.Repo(request.Repo, caller.Value, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var spot = await Place(request, repo.Value, cancellationToken).ConfigureAwait(false);
        if (spot.IsError)
        {
            return spot.Error;
        }

        var tracked = await registry.List(cancellationToken).ConfigureAwait(false);
        var held = tracked.FirstOrDefault(w => string.Equals(w.Ref, spot.Value.Ref, StringComparison.Ordinal));
        var refused = held is null ? Quota(tracked, spot.Value.Repo, caller.Value) : Ownership(held, caller.Value);
        if (refused is not null)
        {
            return refused;
        }

        return await Again(request, spot.Value, held, cancellationToken).ConfigureAwait(false)
            ?? await Make(request, spot.Value, (caller.Value, held), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The tree the caller already holds for this repo, branch and path, as it is now: commits made in it since do not change that it is the same tree, so the strategy (which compares the checkout's
    /// head with a base) is not asked. Null when nothing is held, the record is of another branch or repo, or the folder is gone: then the strategy makes it or says why not.
    /// </summary>
    private async ValueTask<Result<WorktreeView>?> Again(CreateWorktreeRequest request, Spot spot, ManagedWorktree? held, CancellationToken cancellationToken)
    {
        if (held is null || !string.Equals(held.Repo, spot.Repo, StringComparison.Ordinal) || !string.Equals(held.Branch, request.Branch, StringComparison.Ordinal)
            || !string.Equals(held.Path, spot.Path, StringComparison.Ordinal))
        {
            return null;
        }

        var state = await inspector.Inspect(held, cancellationToken).ConfigureAwait(false);
        if (!state.Exists)
        {
            return null;
        }

        Result<WorktreeView> same = WorktreeAccess.View(held, state);
        return same;
    }

    private async ValueTask<Result<Spot>> Place(CreateWorktreeRequest request, (string Name, string Root) repo, CancellationToken cancellationToken)
    {
        var invalid = WorktreeNames.CheckBranch(request.Branch) ?? (request.Issue is { } issue ? WorktreeNames.CheckBranch(issue) : null);
        if (invalid is not null)
        {
            return invalid;
        }

        if (!await inspector.IsBranchName(repo.Root, request.Branch, cancellationToken).ConfigureAwait(false))
        {
            return SindriErrors.WorktreeInvalid.With($"git does not accept '{request.Branch}' as a branch name");
        }

        var root = await worktrees.Root(repo.Root, cancellationToken).ConfigureAwait(false);
        if (root.IsError)
        {
            return root.Error;
        }

        var path = root.Value + "/" + WorktreeNames.Slug(request.Branch, request.Issue);
        return inspector.IsContained(root.Value, path)
            ? new Spot(repo.Name, repo.Root, path, IdOf(path))
            : SindriErrors.WorktreeInvalid.With($"{path} is not inside the worktree root {root.Value}");
    }

    private async ValueTask<Result<WorktreeView>> Make(CreateWorktreeRequest request, Spot spot, (CallerContext Caller, ManagedWorktree? Held) who, CancellationToken cancellationToken)
    {
        var baseCommit = await BaseOf(spot.RepoRoot, cancellationToken).ConfigureAwait(false);
        if (baseCommit.IsError)
        {
            return baseCommit.Error;
        }

        var made = await worktrees.Ensure(new WorktreeRequest(spot.RepoRoot, who.Held?.BaseCommit ?? baseCommit.Value, request.Branch, spot.Path), cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var record = who.Held ?? new ManagedWorktree(spot.Ref, spot.Repo, spot.RepoRoot, request.Branch, spot.Path, who.Caller.Actor, baseCommit.Value,
            await worktrees.Strategy(cancellationToken).ConfigureAwait(false), clock.GetUtcNow());
        await registry.Add(record, cancellationToken).ConfigureAwait(false);
        await tracking.Track(record, cancellationToken).ConfigureAwait(false);
        return WorktreeAccess.View(record, new WorktreeState(Exists: true, Dirty: false, Merged: false));
    }

    private async ValueTask<Result<string>> BaseOf(string repoRoot, CancellationToken cancellationToken)
    {
        Error? last = null;
        foreach (var candidate in _bases)
        {
            var sha = await worktrees.BaseOf(repoRoot, candidate, cancellationToken).ConfigureAwait(false);
            if (sha.IsSuccess)
            {
                return sha.Value;
            }

            last = sha.Error;
        }

        return last ?? SindriErrors.WorktreeGitFailed.With($"{repoRoot} has no commit to start from");
    }

    private static Error? Ownership(ManagedWorktree held, CallerContext caller) =>
        caller.Class == CallerClass.Session && !string.Equals(held.Owner, caller.Actor, StringComparison.Ordinal)
            ? SindriErrors.AuthRefused.With($"{held.Ref} was made by {held.Owner}")
            : null;

    private static Error? Quota(IReadOnlyList<ManagedWorktree> tracked, string repo, CallerContext caller)
    {
        if (tracked.Where(w => string.Equals(w.Repo, repo, StringComparison.Ordinal)).Skip(WorktreeNames.PerRepoCap - 1).Any())
        {
            return SindriErrors.WorktreeQuota.With($"{repo} already holds {WorktreeNames.PerRepoCap} tracked worktrees (fix: sindri worktree sweep, or remove one)");
        }

        return caller.Class == CallerClass.Session && tracked.Where(w => string.Equals(w.Owner, caller.Actor, StringComparison.Ordinal)).Skip(WorktreeNames.PerSessionCap - 1).Any()
            ? SindriErrors.WorktreeQuota.With($"this session already holds {WorktreeNames.PerSessionCap} worktrees (fix: worktree_release one)")
            : null;
    }

    /// <summary>The id of a path: 'wt_' and the first 12 hex digits of its SHA-256, so the same path always has the same id.</summary>
    /// <param name="path">The worktree path.</param>
    /// <returns>The id.</returns>
    internal static string IdOf(string path) => "wt_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12];
}
