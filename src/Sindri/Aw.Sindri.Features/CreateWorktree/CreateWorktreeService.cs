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
/// The command does not hold the command gate while git works (issue 5975): <see cref="WorktreeCreateClaims"/> takes it around the folder's claim and around the record's write. A second create of the
/// same folder waits for the first and gets its tree; creates of other branches of the repo make their trees one after the other.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="worktrees">Makes the worktree through the profile's strategy.</param>
/// <param name="inspector">The git ref check, the containment check and the state of a tree asked for again.</param>
/// <param name="clock">The time of the record.</param>
/// <param name="claims">The two steps under the command gate: the claim of the folder (with the caller and quota checks) and the record's write. Everything else here runs outside the gate (issue 5975).</param>
internal sealed partial class CreateWorktreeService(WorktreeAccess access, ILaunchWorktrees worktrees, IWorktreeInspector inspector, TimeProvider clock, WorktreeCreateClaims claims)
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

        using var running = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, claims.Stopping);   // a stop ends the git work, as it did when the gate held the command
        try
        {
            return await Run(request, caller.Value, running.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (claims.Stopping.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.CommandBusy.With("the process is stopping, so the create was cancelled; run it again after the next start");
        }
    }

    private async ValueTask<Result<WorktreeView>> Run(CreateWorktreeRequest request, CallerContext caller, CancellationToken cancellationToken)
    {
        var repo = await access.Repo(request.Repo, caller, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var spot = await Place(request, repo.Value, cancellationToken).ConfigureAwait(false);
        if (spot.IsError)
        {
            return spot.Error;
        }

        var admitted = await claims.Admit(new WorktreeCreateClaims.Ask(spot.Value.Repo, spot.Value.Path, spot.Value.Ref, caller, request.ReuseClean), cancellationToken).ConfigureAwait(false);
        if (admitted.IsError)
        {
            return admitted.Error;
        }

        try
        {
            return await Build(request, spot.Value, (caller, admitted.Value), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            claims.Release(spot.Value.Ref);
        }
    }

    // outside the gate, with the folder claimed: only this folder is busy while git works
    private async ValueTask<Result<WorktreeView>> Build(CreateWorktreeRequest request, Spot spot, (CallerContext Caller, WorktreeCreateClaims.Admitted Found) now, CancellationToken cancellationToken)
    {
        var held = now.Found.Held;

        // A reuse adds no tree, so it comes before the quota.
        if (held is null && request.ReuseClean && await Reuse(request, spot, now.Caller, cancellationToken).ConfigureAwait(false) is { } reused)
        {
            return reused;
        }

        if (now.Found.OverQuota is { } refused)
        {
            return refused;
        }

        if (await Again(request, spot, held, cancellationToken).ConfigureAwait(false) is { } same)
        {
            return same;
        }

        var turn = WorktreeCreateClaims.Turn(spot.RepoRoot);
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Switched(request, spot, held, cancellationToken).ConfigureAwait(false)
                ?? await Make(request, spot, (now.Caller, held), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = turn.Release();
        }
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
        new IdleWorktreeClaim(worktrees, inspector, clock, claims).Claim(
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

        // why: a step's tree is in no record, so an ask that matched its folder and head would record it as the caller's, and they could remove it under the running step (issue 6354)
        if (request.Branch.StartsWith("wf/", StringComparison.OrdinalIgnoreCase))
        {
            return SindriErrors.WorktreeInvalid.With($"'{request.Branch}' is a workflow run's branch: Sindri makes that worktree for the run, and it stays the run's (fix: to work from it, pick another branch name and pass --base {request.Branch})");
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
        // why: a git that is killed in its checkout leaves a locked tree with an empty index, on the right branch and commit, and the next create would hand it out as good.
        // So a caller that leaves does not end git (only a stop of the process does), and nothing after git ends with the caller: the tree is there and gets its record.
        var made = await worktrees.Ensure(new WorktreeRequest(spot.RepoRoot, start, request.Branch, spot.Path), claims.Stopping).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var record = who.Held is { } held
            ? Renewed(held with { BaseCommit = start }, request.Branch, gone)
            : new ManagedWorktree(spot.Ref, spot.Repo, spot.RepoRoot, request.Branch, spot.Path, who.Caller.Actor, start, await worktrees.Strategy(CancellationToken.None).ConfigureAwait(false), clock.GetUtcNow());
        if (await claims.Track(record).ConfigureAwait(false) is { } untracked)
        {
            return untracked;
        }

        return WorktreeAccess.View(record, new WorktreeState(Exists: true, Dirty: false, Merged: false));
    }

    // a folder git is deleting right now (SND-WT-007), or what a cut-off remove left of one (SND-WT-004): no tree is made in either (issue 5497)
    private Error? Unusable(Spot spot) =>
        claims.Removing(Core.Ids.WorktreeId.From(spot.Ref)) is { } since ? WorktreeRemovals.Busy(Core.Ids.WorktreeId.From(spot.Ref), since)
        : inspector.IsLeftover(spot.Path) ? SindriErrors.WorktreeDirty.With($"{spot.Path} is what a remove that was cut off part-way left: files, and no '.git'. Nothing can check what is in it, so no worktree is made over it (fix: look at what is left, delete the folder yourself, then create again)")
        : null;

    /// <summary>
    /// The record of a tree that had one already. Made again in place of a gone one it is a new tree: it gets its own time and the branch of the request, so the boards don't keep the old tree's PR
    /// (issue 5328). So is a tree the strategy just made on another branch in a folder that was still there (an empty one): the record never keeps a branch the tree is not on (issue 5488).
    /// With its folder still there and on the same branch it is the same tree, and a new time would track it twice.
    /// </summary>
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
}
