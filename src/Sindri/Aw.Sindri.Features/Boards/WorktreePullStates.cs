using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The PR state of each worktree in the worktree list (issue 5042), from what Sindri stores already; nothing here calls GitHub. A worktree's PR is the one its tracked row is bound
/// to (views.db 0018 'view_worktrees'), else the open PR of its repo whose head is the worktree's branch in that repo, never a fork's. An open stored record reads 'open' or 'draft'
/// (<see cref="IReviewFacts"/>); a bound PR with no open record reads 'merged' or 'closed' when <see cref="IOpenPrIndex"/> says so, and has no state otherwise. Each read that
/// fails only leaves its worktrees without a state.
/// </summary>
/// <param name="views">The tracked worktree rows with their bound PRs.</param>
/// <param name="facts">The open PR records, read for the caller.</param>
/// <param name="index">Which bound PRs a stored record says closed or merged.</param>
/// <param name="repos">The 'owner/name' of each profile repo's checkout.</param>
internal sealed class WorktreePullStates(IViewReader views, IReviewFacts facts, IOpenPrIndex index, BoardRepos repos) : IWorktreePulls
{
    internal const string Open = "open";
    internal const string Draft = "draft";
    internal const string Merged = "merged";
    internal const string Closed = "closed";

    public async ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktrees);
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        if (worktrees.Count == 0)
        {
            return states;
        }

        var bound = await Bound(cancellationToken).ConfigureAwait(false);
        var open = await OpenPulls(cancellationToken).ConfigureAwait(false);
        var slugs = open.Count == 0 ? new Dictionary<string, string>(StringComparer.Ordinal) : await Slugs(cancellationToken).ConfigureAwait(false);
        var gone = new Dictionary<string, string>(StringComparer.Ordinal);   // worktree path -> its bound PR that has no open record
        foreach (var worktree in worktrees)
        {
            var pr = worktree.WorktreeId is { } id ? bound.GetValueOrDefault(id.Value) : null;
            if (OpenPull(open, pr, worktree, slugs) is { } pull)
            {
                states[worktree.Path] = pull.Draft ? Draft : Open;
            }
            else if (pr is not null)
            {
                gone[worktree.Path] = pr;
            }
        }

        if (gone.Count > 0)
        {
            await AddClosed(states, gone, cancellationToken).ConfigureAwait(false);
        }

        return states;
    }

    public async ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktrees);
        var heads = new Dictionary<string, string>(StringComparer.Ordinal);
        if (worktrees.Count == 0)
        {
            return heads;
        }

        var bound = await BoundOnBranch(worktrees, cancellationToken).ConfigureAwait(false);
        if (bound.Count == 0)
        {
            return heads;
        }

        var closed = await index.Closed([.. bound.Values.Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        if (closed.IsError || closed.Value is not { } known)
        {
            return heads;
        }

        foreach (var (id, pr) in bound)
        {
            if (known.TryGetValue(pr, out var info) && info is { Merged: true, HeadSha: { } sha } && WorktreeMergedHead.IsFullSha(sha))
            {
                heads[id] = sha;
            }
        }

        return heads;
    }

    // worktree id -> 'owner/name#42' only when the tracked row still names the same branch (a recreated tree on another branch does not inherit an old PR)
    private async ValueTask<Dictionary<string, string>> BoundOnBranch(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken)
    {
        var bound = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return bound;
        }

        var branches = UniqueBranches(worktrees);
        foreach (var row in rows.Value)
        {
            if (branches.TryGetValue(row.Id.Value, out var branch)
                && string.Equals(row.Branch, branch, StringComparison.Ordinal)
                && BoardPr.TryParse(row.PrimaryPr, out var repo, out var number))
            {
                bound[row.Id.Value] = BoardPr.Format(repo, number);
            }
        }

        return bound;
    }

    // ref -> branch, ignoring any duplicate ref whose entries disagree on branch so malformed registry.json never throws or matches the wrong branch
    private static Dictionary<string, string> UniqueBranches(IReadOnlyList<ManagedWorktree> worktrees)
    {
        var branches = new Dictionary<string, string>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        foreach (var worktree in worktrees)
        {
            if (ambiguous.Contains(worktree.Ref))
            {
                continue;
            }

            if (branches.TryGetValue(worktree.Ref, out var seen) && !string.Equals(seen, worktree.Branch, StringComparison.Ordinal))
            {
                _ = branches.Remove(worktree.Ref);
                _ = ambiguous.Add(worktree.Ref);
                continue;
            }

            branches[worktree.Ref] = worktree.Branch;
        }

        return branches;
    }

    // worktree id -> 'owner/name#42' of the tracked rows that are bound to a PR
    private async ValueTask<Dictionary<string, string>> Bound(CancellationToken cancellationToken)
    {
        var bound = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return bound;
        }

        foreach (var row in rows.Value)
        {
            if (BoardPr.TryParse(row.PrimaryPr, out var repo, out var number))
            {
                bound[row.Id.Value] = BoardPr.Format(repo, number);
            }
        }

        return bound;
    }

    // 'owner/name#42' -> the open stored record
    private async ValueTask<Dictionary<string, ReviewPull>> OpenPulls(CancellationToken cancellationToken)
    {
        var open = new Dictionary<string, ReviewPull>(StringComparer.Ordinal);
        var read = await facts.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return open;
        }

        foreach (var pull in read.Value.Pulls)
        {
            _ = open.TryAdd(BoardPr.Format(pull.Repo, pull.Number), pull);
        }

        return open;
    }

    // profile repo name -> 'owner/name', for the repos whose checkout has a usable origin
    private async ValueTask<Dictionary<string, string>> Slugs(CancellationToken cancellationToken)
    {
        var slugs = new Dictionary<string, string>(StringComparer.Ordinal);
        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return slugs;
        }

        foreach (var (checkout, repo) in read.Value)
        {
            if (repo is not null)
            {
                _ = slugs.TryAdd(checkout.Name, repo);
            }
        }

        return slugs;
    }

    // the open record of the PR the worktree is bound to; the one its branch names only when it is bound to none
    private static ReviewPull? OpenPull(Dictionary<string, ReviewPull> open, string? bound, WorktreeView worktree, Dictionary<string, string> slugs) =>
        bound is null ? ByBranch(open.Values, worktree, slugs) : open.GetValueOrDefault(bound);

    // the open PR of the worktree's repo whose head is the worktree's branch in that same repo: a fork's PR with the same branch name says nothing about this tree, nor does one whose head repo is unknown
    private static ReviewPull? ByBranch(IEnumerable<ReviewPull> open, WorktreeView worktree, Dictionary<string, string> slugs) =>
        worktree.Branch.Length == 0 || !slugs.TryGetValue(worktree.Repo, out var slug)
            ? null
            : open.Where(p => string.Equals(p.HeadRef, worktree.Branch, StringComparison.Ordinal) && string.Equals(p.Repo, slug, StringComparison.OrdinalIgnoreCase) && string.Equals(p.HeadRepo, slug, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(static p => p.UpdatedAt).ThenByDescending(static p => p.Number).FirstOrDefault();

    private async ValueTask AddClosed(Dictionary<string, string> states, Dictionary<string, string> gone, CancellationToken cancellationToken)
    {
        var closed = await index.Closed([.. gone.Values.Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        if (closed.IsError || closed.Value is not { } known)
        {
            return;
        }

        foreach (var (path, pr) in gone)
        {
            if (known.TryGetValue(pr, out var info))
            {
                states[path] = info.Merged ? Merged : Closed;
            }
        }
    }
}
