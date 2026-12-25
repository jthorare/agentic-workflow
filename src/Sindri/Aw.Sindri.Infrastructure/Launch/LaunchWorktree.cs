using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Creates a launch's worktree when it is missing.</summary>
internal static class LaunchWorktree
{
    // A checkout of a large repo takes seconds and is never cut off: git killed mid-checkout leaves a locked,
    // half-checked-out worktree, and the next launch would find the directory and use it. It ends with the launch's own
    // cancellation.
    private static readonly TimeSpan _gitBudget = Timeout.InfiniteTimeSpan;

    // why: git drops its lock before the post-checkout hook, so a second start would take the tree as finished, and the first one's clean-up would then take it from under the second
    private static readonly ConcurrentDictionary<string, bool> _making = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes the launch's worktree when its folder is missing. A graph node's and an attended open's go through <paramref name="worktrees"/> (the profile's strategy) as a
    /// <see cref="WorktreeRequest"/> with a 40-hex base and the caller's path; a skill trial's is a detached checkout of the default branch, which has no branch to name, so git makes it directly.
    /// </summary>
    /// <param name="worktrees">The launch's worktrees.</param>
    /// <param name="request">The launch.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <param name="prStartRef">Optional fetched PR head commit or ref to start a fresh PR-scoped worktree at instead of the default branch.</param>
    /// <returns>Null when the worktree is there; SND-LAUNCH-004 naming the path when it could not be made.</returns>
    internal static async ValueTask<Error?> Ensure(ILaunchWorktrees worktrees, LaunchRequest request, CancellationToken cancellationToken, string? prStartRef = null)
    {
        if (request.Worktree is not { } worktree)
        {
            return null;
        }

        if (_making.ContainsKey(worktree))
        {
            return BeingMade(worktree);
        }

        if (Directory.Exists(worktree))
        {
            if (HalfMadeWorktree.Why(worktree) is { } halfMade)
            {
                return SindriErrors.LaunchRepoMissing.With(halfMade);
            }

            return request.Continues is { } saved ? await OnBranch(worktree, saved.WorkBranch, cancellationToken).ConfigureAwait(false) : null;
        }

        if (!_making.TryAdd(worktree, value: true))
        {
            return BeingMade(worktree);
        }

        try
        {
            return await Freed(request.RepoPath, worktree, cancellationToken).ConfigureAwait(false) is { } locked
                ? locked
                : await Make(worktrees, request, worktree, prStartRef, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _making.TryRemove(worktree, out _);
        }
    }

    private static Error BeingMade(string worktree) =>
        SindriErrors.LaunchRepoMissing.With($"{worktree} is not used: another start is making it (fix: start again when that one has ended)");

    // why: a folder deleted by hand leaves its entry, and 'worktree add' refuses the path. Only that entry goes (a repo-wide prune would take others whose folder is away), and only
    // when git lists it as prunable or locked: another start can have made a tree here since the look at the folder. Git refuses a locked one, and a path it does not list is left to the add
    internal static async ValueTask<Error?> Freed(string repoPath, string worktree, CancellationToken cancellationToken)
    {
        if (await OldEntry(repoPath, worktree, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return null;
        }

        if (entry.Prunable && entry.Branch is null && await OnlyName(repoPath, worktree, entry.Head, cancellationToken).ConfigureAwait(false) is { } only)
        {
            return only;
        }

        var removed = await GitProcess.Run(repoPath, ["worktree", "remove", worktree], cancellationToken).ConfigureAwait(false);
        return removed.Exit != 0 && removed.Error.Contains("locked working tree", StringComparison.Ordinal) && !Directory.Exists(worktree)
            ? SindriErrors.LaunchRepoMissing.With(HalfMadeWorktree.Gone(repoPath, worktree, removed.Error.Trim()))
            : null;
    }

    private static async ValueTask<GitWorktrees.Listed?> OldEntry(string repoPath, string worktree, CancellationToken cancellationToken)
    {
        var listed = await GitProcess.Run(repoPath, ["worktree", "list", "--porcelain"], cancellationToken).ConfigureAwait(false);
        var path = GitWorktrees.Normal(worktree);
        return listed.Exit == 0
            ? GitWorktrees.Parse(listed.Output).Find(w => (w.Prunable || w.Locked is not null) && string.Equals(GitWorktrees.Normal(w.Path), path, StringComparison.Ordinal))
            : null;
    }

    // why: the HEAD of a detached tree's entry can be the only name of the commits made there, and git may delete them once the entry is gone
    private static async ValueTask<Error?> OnlyName(string repoPath, string worktree, string head, CancellationToken cancellationToken)
    {
        var alone = await GitProcess.Run(repoPath, ["log", "-1", "--format=%H", head, "--not", "--branches", "--remotes"], cancellationToken).ConfigureAwait(false);
        return alone.Exit == 0 && string.IsNullOrWhiteSpace(alone.Output)
            ? null
            : SindriErrors.LaunchRepoMissing.With($"{worktree} is not used: its folder is gone, and the entry git still has for it may be the only name of the commits made there ({head} is on no branch, or git could not tell). Keep them with git -C {repoPath} branch <name> {head}, then start again. If the folder was only moved, run git -C {repoPath} worktree repair <new folder> instead");
    }

    private static async ValueTask<Error?> Make(ILaunchWorktrees worktrees, LaunchRequest request, string worktree, string? prStartRef, CancellationToken cancellationToken)
    {
        // why: an open's sandbox writes refs under its own namespace only, so its worktree starts on a branch there (sandbox spec §3.9); a Step's comes from the engine on its run branch.
        // A create that is cut off clears up by itself, and the tree it keeps must stay.
        if (request.Node is not null || request.Attended)
        {
            var branch = (request.Continues ?? request.Node) is { } n ? n.WorkBranch : AttendedOpen.Branch(request.Launch);
            var made = await Branched(worktrees, request, (branch, worktree, prStartRef), cancellationToken).ConfigureAwait(false);
            return made is null ? null : NotCreated(worktree, ": " + made.Message);
        }

        return await Detached(worktrees, request, (worktree, prStartRef), cancellationToken).ConfigureAwait(false);
    }

    private static Error NotCreated(string worktree, string why) =>
        SindriErrors.LaunchRepoMissing.With($"the Step's worktree could not be created at {worktree}{why}");

    // why: a continued step is told its work is on the saved branch; a worktree someone switched since would have it commit and push somewhere else
    private static async ValueTask<Error?> OnBranch(string worktree, string branch, CancellationToken cancellationToken)
    {
        var current = (await ViewerProcess.Output("git", ["-C", worktree, "branch", "--show-current"], _gitBudget, cancellationToken).ConfigureAwait(false))?.Trim();
        return string.Equals(current, branch, StringComparison.Ordinal)
            ? null
            : SindriErrors.LaunchRepoMissing.With($"the worktree {worktree} is not on the saved branch {branch}, so the step can't be continued in it (fix: check that branch out there, or re-run the step without continue)");
    }

    // A skill trial (or any Step without a node) gets a detached checkout: a trial starts from the repo's default branch, a PR-scoped Step from the fetched PR head, else HEAD.
    // What a cancelled or failed add made goes only by CutOffCheckout's checks, so that nobody's files go with it.
    private static async ValueTask<Error?> Detached(ILaunchWorktrees worktrees, LaunchRequest request, (string Worktree, string? PrStartRef) target, CancellationToken cancellationToken)
    {
        var start = !string.IsNullOrEmpty(target.PrStartRef) && !IsTrial(request) ? target.PrStartRef
            : IsTrial(request) && await DefaultBranch(request.RepoPath, cancellationToken).ConfigureAwait(false) is { } trunk ? trunk
            : "HEAD";
        var commit = await worktrees.BaseOf(request.RepoPath, start, cancellationToken).ConfigureAwait(false);
        if (commit.IsError)
        {
            return NotCreated(target.Worktree, ": " + commit.Error.Message);
        }

        return await UnfinishedMark.Set(request.RepoPath, target.Worktree, cancellationToken).ConfigureAwait(false) is { } unmarked
            ? NotCreated(target.Worktree, ": " + unmarked.Message)
            : await AddDetached(request.RepoPath, target.Worktree, commit.Value, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Error?> AddDetached(string repoPath, string worktree, string commit, CancellationToken cancellationToken)
    {
        GitRun added;
        try
        {
            added = await GitProcess.Run(repoPath, ["worktree", "add", "--quiet", "--detach", worktree, commit], cancellationToken, budget: _gitBudget).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (await CutOffCheckout.ClearDetached(repoPath, worktree, commit).ConfigureAwait(false) is { } left)
            {
                return NotCreated(worktree, ": " + left.Message);
            }

            throw;
        }

        // why: git refuses a path that is taken before it makes anything, so what is there is somebody else's
        var taken = added.Exit != 0 && IsTaken(added.Error, worktree);
        if (added.Exit == 0 || taken)
        {
            await UnfinishedMark.Clear(repoPath, worktree).ConfigureAwait(false);
            return taken ? NotCreated(worktree, ": " + GitWorktrees.Reason(added)) : null;
        }

        var kept = await CutOffCheckout.ClearDetached(repoPath, worktree, commit).ConfigureAwait(false);
        var said = ": " + GitWorktrees.Reason(added);
        return NotCreated(worktree, kept is null ? said : said + "; " + kept.Message);
    }

    private static bool IsTaken(string error, string worktree) =>
        error.Contains($"'{worktree}' already exists", StringComparison.Ordinal) || error.Contains($"'{worktree}' is a missing but", StringComparison.Ordinal);

    // A graph node's worktree starts on its own new branch from the fetched PR head (for PR-scoped skills) else the repo's default branch (HEAD when there is none), an attended open's from HEAD; a branch an earlier launch of the same node run
    // made is checked out again at its own tip, so a relaunch after a swept worktree keeps its commits.
    private static async ValueTask<Error?> Branched(ILaunchWorktrees worktrees, LaunchRequest request, (string Branch, string Worktree, string? PrStartRef) target, CancellationToken cancellationToken)
    {
        var existing = await worktrees.BaseOf(request.RepoPath, "refs/heads/" + target.Branch, cancellationToken).ConfigureAwait(false);
        if (existing.IsError && request.Continues is not null)
        {
            return SindriErrors.LaunchRepoMissing.With($"the saved branch {target.Branch} is gone, so the step can't be continued on it (fix: re-run the step without continue)");
        }

        var start = existing.IsSuccess ? existing
            : !string.IsNullOrEmpty(target.PrStartRef) ? await worktrees.BaseOf(request.RepoPath, target.PrStartRef, cancellationToken).ConfigureAwait(false)
            : await worktrees.BaseOf(request.RepoPath, request.Node is not null && await DefaultBranch(request.RepoPath, cancellationToken).ConfigureAwait(false) is { } trunk ? trunk : "HEAD", cancellationToken).ConfigureAwait(false);
        if (start.IsError)
        {
            return start.Error;
        }

        var made = await worktrees.Ensure(new WorktreeRequest(request.RepoPath, start.Value, target.Branch, target.Worktree), cancellationToken).ConfigureAwait(false);
        return made.IsError ? made.Error : null;
    }

    /// <summary>Whether the launch is a skill trial's Step (its instance is a 'skill-trial' recipe's).</summary>
    internal static bool IsTrial(LaunchRequest request) => !request.Attended && request.Instance is { } instance && SkillTrialRecipe.IsTrial(instance.Value);

    /// <summary>The origin's HEAD branch ('origin/main'), else a local 'main'; null when neither is there (the worktree then starts at HEAD).</summary>
    internal static async ValueTask<string?> DefaultBranch(string repoPath, CancellationToken cancellationToken)
    {
        foreach (var candidate in new[] { await ViewerProcess.Output("git", ["-C", repoPath, "symbolic-ref", "--short", "refs/remotes/origin/HEAD"], _gitBudget, cancellationToken).ConfigureAwait(false), "main" })
        {
            var name = candidate?.Trim();
            if (!string.IsNullOrEmpty(name) && await ViewerProcess.Output("git", ["-C", repoPath, "rev-parse", "--verify", "--quiet", name + "^{commit}"], _gitBudget, cancellationToken).ConfigureAwait(false) is not null)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Removes a trial's worktree with plain 'git worktree remove' (never forced): a tree with changes in it, or commits on no branch (it is detached, so a plain remove would drop them), is kept, and the warning names it so the agent's work is never lost.</summary>
    /// <param name="repoPath">The repo.</param>
    /// <param name="worktree">The worktree.</param>
    /// <param name="warn">Where the one warning line goes.</param>
    internal static async ValueTask Remove(string repoPath, string worktree, Action<string> warn)
    {
        var count = await ViewerProcess.Output("git", ["-C", worktree, "rev-list", "--count", "HEAD", "--not", "--branches", "--remotes"], _gitBudget, CancellationToken.None).ConfigureAwait(false);
        if (count is null)
        {
            // why: a git error must not drop the commit guard; nothing on disk means nothing to keep
            if (Directory.Exists(worktree))
            {
                warn($"warn: the skill trial's worktree {worktree} was kept: git could not check it for commits on no branch; remove it by hand with git worktree remove --force when you have looked");
            }

            return;
        }

        if (int.TryParse(count.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var commits) && commits > 0)
        {
            warn($"warn: the skill trial's worktree {worktree} was kept: it holds {commits.ToString(System.Globalization.CultureInfo.InvariantCulture)} commit{(commits == 1 ? string.Empty : "s")} that are on no branch; branch them or remove it by hand with git worktree remove --force when you have looked");   // why: the trial worktree is detached, so removing it would drop them
            return;
        }

        if (Directory.Exists(worktree) && await WorktreeUnfinished.Why(worktree, CancellationToken.None).ConfigureAwait(false) is { } unfinished)
        {
            warn($"warn: the skill trial's worktree was kept: {unfinished.Message}; remove it by hand with git worktree remove --force when you have looked");
            return;
        }

        var removed = await ViewerProcess.Output("git", ["-C", repoPath, "-c", "core.fsmonitor=", "-c", "core.hooksPath=/dev/null", "-c", "status.showUntrackedFiles=all", "worktree", "remove", worktree], _gitBudget, CancellationToken.None).ConfigureAwait(false);
        if (removed is null && Directory.Exists(worktree))
        {
            warn($"warn: the skill trial's worktree {worktree} was kept: git would not remove it (changes in it?); remove it by hand with git worktree remove --force when you have looked");
        }
    }
}
