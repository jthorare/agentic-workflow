using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>
/// Makes a tracked worktree in the repo's one worktree root (D13). The branch passes the pure rules and git's own ref check; the folder is the sanitized branch under the root and must stay inside it once
/// links are resolved; the base is the one the request names (a commit, a branch, 'origin/&lt;branch&gt;'), else the repo's main branch, as it is now (nothing is fetched). A branch that exists is checked out as it
/// is when the base is its own tip, and is SND-WT-002 at any other base: nothing is reset. A session is held to 3 worktrees, any repo to 64, counting only the trees whose folder is still there; asking again for a worktree the caller already made returns it, whatever was
/// committed in it since, unless the request names a base that is neither the one it was made from nor its head now (SND-WT-002). Asking for the branch a person switched that tree to
/// ('git switch' in its folder) returns it too, and moves the record to that branch.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="worktrees">Makes the worktree through the profile's strategy.</param>
/// <param name="registry">Tracks it.</param>
/// <param name="inspector">The git ref check, the containment check, the folder check of the quota and the state of a tree asked for again.</param>
/// <param name="clock">The time of the record.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
/// <param name="removals">The trees a remove is deleting: a create in such a folder is refused.</param>
internal sealed class CreateWorktreeService(WorktreeAccess access, ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, TimeProvider clock, IWorktreeTracking tracking, WorktreeRemovals removals)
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

        var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        return await Admit(request, spot.Value, (caller.Value, loaded.Value), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<WorktreeView>> Admit(CreateWorktreeRequest request, Spot spot, (CallerContext Caller, IReadOnlyList<ManagedWorktree> Tracked) now, CancellationToken cancellationToken)
    {
        var held = now.Tracked.FirstOrDefault(w => string.Equals(w.Ref, spot.Ref, StringComparison.Ordinal));
        if (held is not null && Ownership(held, now.Caller) is { } notYours)
        {
            return notYours;
        }

        // A reuse adds no tree, so it comes before the quota.
        if (held is null && request.ReuseClean && await Reuse(request, spot, now.Caller, cancellationToken).ConfigureAwait(false) is { } reused)
        {
            return reused;
        }

        if (Quota(now.Tracked, held, spot.Repo, now.Caller) is { } refused)
        {
            return refused;
        }

        return await Again(request, spot, held, cancellationToken).ConfigureAwait(false)
            ?? await Switched(request, spot, held, cancellationToken).ConfigureAwait(false)
            ?? await Make(request, spot, (now.Caller, held), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The tree the caller holds at this path, after a person moved it to the request's branch ('git switch -c feat-x' in the 'feat/x' tree: both names share the folder 'feat-x' and so the id). The
    /// strategy is asked whether the folder is a checkout of that branch at the head it has now, so commits made since the switch don't matter. When it is, the record follows the tree
    /// (issue 5488): it gets the branch and a time of its own, like a tree made again, so the boards track the new branch and don't keep the old branch's PR. A folder on any other branch is the
    /// strategy's SND-WT-002. Null when nothing is held here, the record has this branch already, or the folder is gone or has no head to read: then <see cref="Make"/> answers.
    /// </summary>
    private async ValueTask<Result<WorktreeView>?> Switched(CreateWorktreeRequest request, Spot spot, ManagedWorktree? held, CancellationToken cancellationToken)
    {
        if (held is null || !SameSpot(held, spot) || string.Equals(held.Branch, request.Branch, StringComparison.Ordinal) || !inspector.HasGit(held.Path))   // why: read in a folder without its own '.git', HEAD is the HEAD of a checkout above it
        {
            return null;
        }

        var head = await worktrees.BaseOf(held.Path, "HEAD", cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return null;
        }

        var checkout = await worktrees.Ensure(new WorktreeRequest(spot.RepoRoot, head.Value, request.Branch, spot.Path), cancellationToken).ConfigureAwait(false);
        if (checkout.IsError)
        {
            return checkout.Error;
        }

        var moved = held with { Branch = request.Branch, CreatedAt = clock.GetUtcNow() };
        if (request.Base is { } named && await OtherBase(named, spot, moved, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return other;
        }

        var added = await registry.Add(moved, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        await tracking.Track(moved, cancellationToken).ConfigureAwait(false);
        return WorktreeAccess.View(moved, await inspector.Inspect(moved, cancellationToken).ConfigureAwait(false));
    }

    private static bool SameSpot(ManagedWorktree held, Spot spot) =>
        string.Equals(held.Repo, spot.Repo, StringComparison.Ordinal) && string.Equals(held.Path, spot.Path, StringComparison.Ordinal);

    /// <summary>
    /// The tree the caller already holds for this repo, branch and path, as it is now: commits made in it since do not change that it is the same tree, so the strategy (which compares the checkout's
    /// head with a base) is not asked. Null when nothing is held, the record is of another branch (<see cref="Switched"/> looks at that) or repo, or the folder is gone: then the strategy makes it or says why not.
    /// </summary>
    private async ValueTask<Result<WorktreeView>?> Again(CreateWorktreeRequest request, Spot spot, ManagedWorktree? held, CancellationToken cancellationToken)
    {
        if (held is null || !SameSpot(held, spot) || !string.Equals(held.Branch, request.Branch, StringComparison.Ordinal))
        {
            return null;
        }

        var state = await inspector.Inspect(held, cancellationToken).ConfigureAwait(false);
        if (!state.Exists)
        {
            return null;
        }

        Result<WorktreeView> same = request.Base is { } named && await OtherBase(named, spot, held, cancellationToken).ConfigureAwait(false) is { } other
            ? other
            : WorktreeAccess.View(held, state);
        return same;
    }

    /// <summary>Why the held tree is not the one a request with a base asks for: the base is unknown, or it is neither the commit the tree was made from nor the tree's head now (a branch named as its own base moves with its commits). Null when it is the same tree.</summary>
    private async ValueTask<Error?> OtherBase(string named, Spot spot, ManagedWorktree held, CancellationToken cancellationToken)
    {
        var asked = await Named(spot.RepoRoot, named, cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        if (string.Equals(asked.Value, held.BaseCommit, StringComparison.Ordinal))
        {
            return null;
        }

        var head = await worktrees.BaseOf(held.Path, "HEAD", cancellationToken).ConfigureAwait(false);
        return head.IsSuccess && string.Equals(head.Value, asked.Value, StringComparison.Ordinal)
            ? null
            : SindriErrors.WorktreeConflict.With($"{held.Ref} already holds {held.Branch} from {held.BaseCommit}, not from {named} ({asked.Value}); it is not reset (fix: sindri worktree remove {held.Ref} first, or pick another branch)");
    }

    /// <summary>Re-points an idle tree of the caller's to the request's branch (reuse-clean); null when none qualifies. The start is resolved only once a tree qualifies.</summary>
    private ValueTask<Result<WorktreeView>?> Reuse(CreateWorktreeRequest request, Spot spot, CallerContext caller, CancellationToken cancellationToken) =>
        new IdleWorktreeClaim(worktrees, registry, inspector, clock, tracking).Claim(
            new IdleWorktreeClaim.Want(spot.Repo, request.Branch, caller.Actor, request.Base is not null),
            ct => request.Base is { } named ? Named(spot.RepoRoot, named, ct) : BaseOf(spot.RepoRoot, ct),
            cancellationToken);

    private async ValueTask<Result<Spot>> Place(CreateWorktreeRequest request, (string Name, string Root) repo, CancellationToken cancellationToken)
    {
        var invalid = (request.Base is { } named ? WorktreeNames.CheckBase(named) : null) ?? WorktreeNames.CheckBranch(request.Branch) ?? (request.Issue is { } issue ? WorktreeNames.CheckBranch(issue) : null);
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
        var spot = new Spot(repo.Name, repo.Root, path, WorktreeNames.IdOf(path));
        return !inspector.IsContained(root.Value, path) ? SindriErrors.WorktreeInvalid.With($"{path} is not inside the worktree root {root.Value}")
            : Unusable(spot) is { } unusable ? unusable : spot;
    }

    private async ValueTask<Result<WorktreeView>> Make(CreateWorktreeRequest request, Spot spot, (CallerContext Caller, ManagedWorktree? Held) who, CancellationToken cancellationToken)
    {
        var baseCommit = request.Base is { } named
            ? await Named(spot.RepoRoot, named, cancellationToken).ConfigureAwait(false)
            : await BaseOf(spot.RepoRoot, cancellationToken).ConfigureAwait(false);
        if (baseCommit.IsError)
        {
            return baseCommit.Error;
        }

        // A record whose folder is gone is made again where it started, unless the request names its own base.
        var start = request.Base is null ? who.Held?.BaseCommit ?? baseCommit.Value : baseCommit.Value;
        var gone = !inspector.FolderExists(spot.Path);
        var made = await worktrees.Ensure(new WorktreeRequest(spot.RepoRoot, start, request.Branch, spot.Path), cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var record = who.Held is { } held
            ? Renewed(held with { BaseCommit = start }, request.Branch, gone)
            : new ManagedWorktree(spot.Ref, spot.Repo, spot.RepoRoot, request.Branch, spot.Path, who.Caller.Actor, start, await worktrees.Strategy(cancellationToken).ConfigureAwait(false), clock.GetUtcNow());
        var added = await registry.Add(record, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        await tracking.Track(record, cancellationToken).ConfigureAwait(false);
        return WorktreeAccess.View(record, new WorktreeState(Exists: true, Dirty: false, Merged: false));
    }

    /// <summary>
    /// The record of a tree that had one already. Made again in place of a gone one it is a new tree: it gets its own time and the branch of the request, so the boards don't keep the old tree's PR
    /// (issue 5328). So is a tree the strategy just made on another branch in a folder that was still there (an empty one): the record never keeps a branch the tree is not on (issue 5488).
    /// With its folder still there and on the same branch it is the same tree, and a new time would track it twice.
    /// </summary>
    // a folder git is deleting right now (SND-WT-007), or what a cut-off remove left of one (SND-WT-004): no tree is made in either (issue 5497)
    private Error? Unusable(Spot spot) =>
        removals.Since(Core.Ids.WorktreeId.From(spot.Ref)) is { } since ? WorktreeRemovals.Busy(Core.Ids.WorktreeId.From(spot.Ref), since)
        : inspector.IsLeftover(spot.Path) ? SindriErrors.WorktreeDirty.With($"{spot.Path} is what a remove that was cut off part-way left: files, and no '.git'. Nothing can check what is in it, so no worktree is made over it (fix: look at what is left, delete the folder yourself, then create again)")
        : null;

    private ManagedWorktree Renewed(ManagedWorktree held, string branch, bool gone) =>
        gone || !string.Equals(held.Branch, branch, StringComparison.Ordinal) ? held with { Branch = branch, CreatedAt = clock.GetUtcNow() } : held;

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

    /// <summary>
    /// The commit a named base points at now. 'origin/&lt;branch&gt;' is read as the remote branch first, so a local branch of that name never stands in for it. A base git can't resolve is SND-WT-008;
    /// SND-WT-001 (a base that could be an option) stays as it is.
    /// </summary>
    private async ValueTask<Result<string>> Named(string repoRoot, string named, CancellationToken cancellationToken)
    {
        string[] candidates = named.StartsWith("origin/", StringComparison.Ordinal) ? ["refs/remotes/" + named, named] : [named];
        foreach (var candidate in candidates)
        {
            var sha = await worktrees.BaseOf(repoRoot, candidate, cancellationToken).ConfigureAwait(false);
            if (sha.IsSuccess || !string.Equals(sha.Error.Code, SindriErrors.WorktreeGitFailed.Code, StringComparison.Ordinal))
            {
                return sha;
            }
        }

        return SindriErrors.WorktreeBaseUnknown.With($"{named} is not a commit of {repoRoot} as it is now; nothing is fetched (fix: git fetch it first, or name a commit sha, a branch or origin/<branch>)");
    }

    private static Error? Ownership(ManagedWorktree held, CallerContext caller) =>
        caller.Class == CallerClass.Session && !string.Equals(held.Owner, caller.Actor, StringComparison.Ordinal)
            ? SindriErrors.AuthRefused.With($"{held.Ref} was made by {held.Owner}")
            : null;

    /// <summary>
    /// Why one more tree is too many, or null. Only a record whose folder is there counts: a tree that 'git worktree remove' took away keeps its record until a sweep or a remove. So a tree the caller already
    /// holds needs no room while its folder is there, and needs it again once the folder is gone.
    /// </summary>
    private Error? Quota(IReadOnlyList<ManagedWorktree> tracked, ManagedWorktree? held, string repo, CallerContext caller)
    {
        if (held is not null && inspector.FolderExists(held.Path))
        {
            return null;
        }

        if (tracked.Where(w => string.Equals(w.Repo, repo, StringComparison.Ordinal) && inspector.FolderExists(w.Path)).Skip(WorktreeNames.PerRepoCap - 1).Any())
        {
            return SindriErrors.WorktreeQuota.With($"{repo} already holds {WorktreeNames.PerRepoCap} tracked worktrees (fix: sindri worktree sweep, or remove one)");
        }

        return caller.Class == CallerClass.Session && tracked.Where(w => string.Equals(w.Owner, caller.Actor, StringComparison.Ordinal) && inspector.FolderExists(w.Path)).Skip(WorktreeNames.PerSessionCap - 1).Any()
            ? SindriErrors.WorktreeQuota.With($"this session already holds {WorktreeNames.PerSessionCap} worktrees (fix: worktree_release one)")
            : null;
    }
}
