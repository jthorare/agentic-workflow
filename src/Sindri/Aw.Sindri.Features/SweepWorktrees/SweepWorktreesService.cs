using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>
/// Reclaims worktrees that are done: tracked, the folder is there, nothing is uncommitted or untracked, and either the branch has commits of its own that came into the repo's main branch through a merge
/// commit (a branch that only moved onto main has no work and is kept) or its bound PR is recorded as merged and HEAD sits on that PR's merged head commit (issue 5336; any commit added after the merge keeps it).
/// Never by age, never forced: without Apply it only lists them; with Apply each goes through the same checks as 'sindri worktree remove', so a tree that turned dirty or holds unpushed commits is kept
/// (SND-WT-004) and reported in Skipped. So is a tree with ignored files worth keeping (<see cref="IgnoredFiles"/>, issue 6140), in the dry run too, with the files named. A person's sweep also goes over the worktrees that launches made under '.claude/worktrees' (<see cref="ILocalWorktrees"/>, issue 7651); any other untracked worktree is listed by 'worktree list' and never swept.
/// A person sweeps every tracked tree; a session only those it may touch (<see cref="WorktreeAccess.MayTouch"/>: the ones it made), and no others are listed or dropped. A tracked record whose folder is gone is dropped on Apply. The sweep holds no command gate (issue 5497): each remove takes it around its own two writes, and a tree another remove works on, or one made again since the sweep read it, is skipped (SND-WT-007).
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="removal">Removes a tracked worktree through the strategy that made it, updates the registry and tells the boards.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="pulls">The merged PR head commits from stored PR records (issue 5336).</param>
/// <param name="local">The worktrees that launches made, which no registry holds.</param>
/// <param name="logger">Where a PR read that threw is logged.</param>
internal sealed partial class SweepWorktreesService(
    WorktreeAccess access, TrackedWorktreeRemoval removal, IWorktreeRegistry registry, IWorktreeInspector inspector, IWorktreePulls pulls,
    ILocalWorktrees local, ILogger<SweepWorktreesService> logger)
    : IService<SweepWorktreesRequest, SweepWorktreesResponse>
{
    public async ValueTask<Result<SweepWorktreesResponse>> Handle(SweepWorktreesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (caller.Value.Class is not (CallerClass.Human or CallerClass.Session))
        {
            return SindriErrors.AuthRefused.With("sweeping worktrees is for a person or an agent session: run 'sindri worktree sweep'");
        }

        var repo = request.Repo is null ? null : await access.Repo(request.Repo, caller.Value, cancellationToken).ConfigureAwait(false);
        if (repo is { IsError: true } failed)
        {
            return failed.Error;
        }

        var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var name = repo?.Value.Name;
        var tracked = loaded.Value.Where(w => (name is null || string.Equals(w.Repo, name, StringComparison.Ordinal)) && WorktreeAccess.MayTouch(w, caller.Value) is null).ToList();
        var swept = await Sweep(tracked, request.Apply, cancellationToken).ConfigureAwait(false);
        return swept.IsSuccess ? await WithLocal(swept.Value, name, caller.Value, cancellationToken).ConfigureAwait(false) : swept;
    }

    private async ValueTask<Result<SweepWorktreesResponse>> WithLocal(
        SweepWorktreesResponse swept, string? repo, CallerContext caller, CancellationToken cancellationToken)
    {
        if (caller.Class != CallerClass.Human)
        {
            return swept;   // why: nothing records which session a launch's tree belongs to
        }

        var found = await local.Sweep(repo, swept.Applied, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            // why no error: the tracked trees are gone by now, and the answer must still name them
            return swept with { Skipped = [.. swept.Skipped, new SweepSkip(".claude/worktrees", found.Error.Code, found.Error.Message)] };
        }

        return new SweepWorktreesResponse(
            swept.Applied,
            [.. swept.Reclaimed, .. found.Value.Removed],
            [.. swept.Skipped, .. found.Value.Kept.Select(static k => new SweepSkip(k.Key, SindriErrors.WorktreeInUse.Code, k.Value))])
        {
            Cleared = found.Value.Cleared.Count > 0 ? found.Value.Cleared : null,
        };
    }

    private async ValueTask<Result<SweepWorktreesResponse>> Sweep(List<ManagedWorktree> tracked, bool apply, CancellationToken cancellationToken)
    {
        var context = new SweepContext(removal, apply, [], []);
        var mergedHeads = await ReadMergedHeads(tracked, cancellationToken).ConfigureAwait(false);
        foreach (var worktree in tracked)
        {
            var mergedHead = mergedHeads.GetValueOrDefault(worktree.Ref);
            var state = await WorktreeMergedHead.Inspect(inspector, worktree, mergedHead, cancellationToken).ConfigureAwait(false);
            if (state.Missing && apply)
            {
                var dropped = await Forget(worktree, cancellationToken).ConfigureAwait(false);
                if (dropped is not null)
                {
                    return dropped;
                }
            }

            if (!state.Reclaimable)
            {
                continue;
            }

            if (await IgnoredFiles.KeptFor(inspector, worktree.Path, cancellationToken).ConfigureAwait(false) is { } kept)
            {
                context.Skipped.Add(new SweepSkip(worktree.Ref, SindriErrors.WorktreeDirty.Code, kept));
                continue;
            }

            var fatal = await ReclaimOne(context, worktree, state, mergedHead, cancellationToken).ConfigureAwait(false);
            if (fatal is not null)
            {
                return fatal;
            }
        }

        return new SweepWorktreesResponse(apply, context.Reclaimed, context.Skipped);
    }

    private async ValueTask<IReadOnlyDictionary<string, string>> ReadMergedHeads(List<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        try
        {
            return await pulls.MergedHeads(tracked, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException && !cancellationToken.IsCancellationRequested)   // boundary: a PR read that throws skips squash-merge hints, never git-ancestry sweeps
        {
            LogNoMergedHeads(logger, e.GetType().Name, e.Message);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The worktree sweep has no merged PR heads: the read threw {Type}: {Detail}")]
    private static partial void LogNoMergedHeads(ILogger logger, string type, string detail);

    private static async ValueTask<Error?> ReclaimOne(
        SweepContext context,
        ManagedWorktree worktree,
        WorktreeState state,
        string? mergedHead,
        CancellationToken cancellationToken)
    {
        if (!context.Apply)
        {
            context.Reclaimed.Add(WorktreeAccess.View(worktree, state));
            return null;
        }

        var removed = await context.Removal.RemoveKeepingIgnored(worktree, mergedHead, cancellationToken).ConfigureAwait(false);
        if (removed.IsSuccess)
        {
            context.Reclaimed.Add(WorktreeAccess.View(worktree, state));
            return null;
        }

        if (string.Equals(removed.Error.Code, SindriErrors.WorktreeRegistryUnusable.Code, StringComparison.Ordinal))
        {
            return removed.Error;
        }

        if (string.Equals(removed.Error.Code, SindriErrors.WorktreeUnknown.Code, StringComparison.Ordinal))
        {
            return null;   // somebody else removed it since the sweep read it: nothing is left to reclaim, and nothing was skipped
        }

        context.Skipped.Add(new SweepSkip(worktree.Ref, removed.Error.Code, removed.Error.Message));
        return null;
    }

    private sealed record SweepContext(TrackedWorktreeRemoval Removal, bool Apply, List<WorktreeView> Reclaimed, List<SweepSkip> Skipped);

    // a record whose folder is gone: the same remove drops it (nothing is left to check or delete), under the gate and never while another remove works on it
    private async ValueTask<Error?> Forget(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        var dropped = await removal.Remove(worktree, cancellationToken).ConfigureAwait(false);
        return dropped.IsError && string.Equals(dropped.Error.Code, SindriErrors.WorktreeRegistryUnusable.Code, StringComparison.Ordinal) ? dropped.Error : null;
    }
}
