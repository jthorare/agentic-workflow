using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The worktrees of a card, and their removal for 'board_settle' (never forced). A tracked tree is the card's when its row names the card, or names the card's PR and no other card. A row that names another
/// PR or another card is left alone, and so is a tree made again at the same path for another branch. The trees the card's workflow runs made are in no registry (<see cref="CardRunWorktrees"/>, issue 5849).
/// A tree with changes, commits that are not pushed, an agent in it, a lock or ignored files worth keeping (<see cref="IgnoredFiles"/>, issue 6047) stays. The answer names it.
/// </summary>
/// <param name="views">The tracked worktree rows: which card and PR each serves.</param>
/// <param name="registry">The worktrees the manager holds; a row with no record here is a tree that is gone.</param>
/// <param name="removal">Removes one tree.</param>
/// <param name="runTrees">The trees the card's workflow runs made.</param>
/// <param name="inspector">Reads the commit a tree sits on and its ignored files.</param>
/// <param name="agents">Whether an agent works in a tree.</param>
internal sealed class BoardSettleWorktrees(IViewReader views, IWorktreeRegistry registry, TrackedWorktreeRemoval removal, CardRunWorktrees runTrees, IWorktreeInspector inspector, WorktreeAgents agents)
{
    private const int MaxNamed = 5;

    // the refusals that are about the tree itself: it stays and the card moves on
    private static readonly string[] _stays = [SindriErrors.WorktreeDirty.Code, SindriErrors.WorktreeInUse.Code, SindriErrors.WorktreeGitFailed.Code];

    /// <summary>Removes the card's worktrees, one by one.</summary>
    /// <param name="run">The run that settles the card.</param>
    /// <param name="card">The card.</param>
    /// <param name="pr">The card's PR, 'owner/name#42' with the repo in lower case.</param>
    /// <param name="mergedHead">The merged PR's head commit sha (issue 5336), or null when none was stored.</param>
    /// <param name="cancellationToken">Cancels the reads and the git calls.</param>
    /// <returns>The trees this call removed and the ones that stay; an error when the trees can't be read or the process stops, with the trees removed until then (<see cref="SettledWorktrees.On"/>).</returns>
    internal async ValueTask<Result<SettledWorktrees>> Remove(WorkflowRunId run, BoardCardRow card, string pr, string? mergedHead, CancellationToken cancellationToken)
    {
        var rows = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var made = await runTrees.Of(card, run, loaded.Value, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        var branches = rows.Value.Where(row => Serves(row, card, pr)).ToDictionary(static row => row.Id.Value, static row => row.Branch, StringComparer.Ordinal);
        var tracked = loaded.Value.Where(w => branches.TryGetValue(w.Ref, out var branch) && string.Equals(w.Branch, branch, StringComparison.Ordinal));
        return await RemoveAll([.. tracked.Select(static w => new CardWorktree(w, Run: null)), .. made.Value], mergedHead, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SettledWorktrees>> RemoveAll(IReadOnlyList<CardWorktree> trees, string? mergedHead, CancellationToken cancellationToken)
    {
        var removed = new List<string>();
        var kept = new List<KeptWorktree>();
        foreach (var worktree in trees)
        {
            var gone = await RemoveOne(worktree, mergedHead, cancellationToken).ConfigureAwait(false);
            if (gone.IsSuccess)
            {
                removed.Add(worktree.Name);
            }
            else if (_stays.Contains(gone.Error.Code, StringComparer.Ordinal))
            {
                var path = worktree.Tree.Path;
                kept.Add(new KeptWorktree(path, gone.Error.Message.Contains(path, StringComparison.Ordinal) ? gone.Error.Message : $"{path}: {gone.Error.Message}"));
            }
            else if (!string.Equals(gone.Error.Code, SindriErrors.WorktreeUnknown.Code, StringComparison.Ordinal))   // why: a tree somebody else removed meanwhile is gone too, so it doesn't stop the card
            {
                return new SettledWorktrees(removed, kept).On(gone.Error);
            }
        }

        return new SettledWorktrees(removed, kept);
    }

    private async ValueTask<Result<Unit>> RemoveOne(CardWorktree worktree, string? mergedHead, CancellationToken cancellationToken)
    {
        var (tree, run) = worktree;
        if (agents.In(tree.Path) is { } busy)
        {
            return SindriErrors.WorktreeInUse.With(busy);
        }

        var reason = run is null
            ? await IgnoredIn(tree.Path, cancellationToken).ConfigureAwait(false)
            : await StaysFor(tree, run, worktree.Unsure, mergedHead, cancellationToken).ConfigureAwait(false);
        if (reason is not null)
        {
            return SindriErrors.WorktreeInUse.With(reason);
        }

        return run is null
            ? await removal.Remove(tree, mergedHead, cancellationToken).ConfigureAwait(false)
            : await removal.RemoveUntracked(tree, mergedHead, cancellationToken).ConfigureAwait(false);
    }

    // why a run's tree stays before the checks every removal makes; null when nothing speaks for it
    private async ValueTask<string?> StaysFor(ManagedWorktree tree, WorkflowRunRow run, bool unsure, string? mergedHead, CancellationToken cancellationToken)
    {
        if (unsure)
        {
            return $"more than one workflow run may have made {tree.Path}, and it is on no run's branch";
        }

        if (run.EndedAt is null)
        {
            return $"the run {run.Id.Value} that made {tree.Path} has not ended";
        }

        // why: on another branch somebody took the idle tree for their own work, which may be clean and pushed between two steps
        var taken = tree.Branch.Length > 0 && !CardRunWorktrees.IsBranchOf(run.Id, tree.Branch);
        if (taken && !await WorktreeMergedHead.Matches(inspector, tree.Path, mergedHead, cancellationToken).ConfigureAwait(false))
        {
            return $"{tree.Path} is on the branch {tree.Branch} now, which the run that made it did not make";
        }

        return await IgnoredIn(tree.Path, cancellationToken).ConfigureAwait(false);
    }

    // neither git nor the removal looks at ignored files, so this does, for every tree a settle removes
    private async ValueTask<string?> IgnoredIn(string path, CancellationToken cancellationToken)
    {
        if (await inspector.Ignored(path, cancellationToken).ConfigureAwait(false) is not { } ignored)
        {
            return $"the files git ignores in {path} can't be listed";
        }

        var worth = IgnoredFiles.Worth(ignored);
        return worth.Count == 0 ? null : $"{path} holds ignored files that a remove would delete: {string.Join(", ", worth.Take(MaxNamed))}{(worth.Count > MaxNamed ? ", …" : string.Empty)}";
    }

    private static bool Serves(WorktreeRow row, BoardCardRow card, string pr)
    {
        var samePull = BoardPr.TryParse(row.PrimaryPr, out var repo, out var number) && string.Equals(BoardPr.Format(repo, number), pr, StringComparison.Ordinal);
        return row.Card is { } held ? held == card.Id && (samePull || row.PrimaryPr is null) : samePull;
    }
}
