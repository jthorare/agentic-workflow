using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The worktrees of a card, and their removal for 'board_settle' (never forced). A tree is the card's when its tracked row names the card, or names the card's PR and no other card. A row that names another
/// PR or another card is left alone, and so is a tree made again at the same path for another branch.
/// </summary>
/// <param name="views">The tracked worktree rows: which card and PR each serves.</param>
/// <param name="registry">The worktrees the manager holds; a row with no record here is a tree that is gone.</param>
/// <param name="removal">Removes one tree.</param>
internal sealed class BoardSettleWorktrees(IViewReader views, IWorktreeRegistry registry, TrackedWorktreeRemoval removal)
{
    /// <summary>Removes the card's worktrees, one by one; the first that can't go stops it.</summary>
    /// <param name="card">The card.</param>
    /// <param name="pr">The card's PR, 'owner/name#42' with the repo in lower case.</param>
    /// <param name="mergedHead">The merged PR's head commit sha (issue 5336), or null when none was stored.</param>
    /// <param name="cancellationToken">Cancels the reads and the git calls.</param>
    /// <returns>The ids of the trees this call removed; none when none is left; the SND-WT error of the first one kept.</returns>
    internal async ValueTask<Result<IReadOnlyList<string>>> Remove(BoardCardRow card, string pr, string? mergedHead, CancellationToken cancellationToken)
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

        var branches = rows.Value.Where(row => Serves(row, card, pr)).ToDictionary(static row => row.Id.Value, static row => row.Branch, StringComparer.Ordinal);
        var removed = new List<string>();
        foreach (var worktree in loaded.Value)
        {
            if (!branches.TryGetValue(worktree.Ref, out var branch) || !string.Equals(worktree.Branch, branch, StringComparison.Ordinal))
            {
                continue;
            }

            var gone = await removal.Remove(worktree, mergedHead, cancellationToken).ConfigureAwait(false);
            if (gone.IsSuccess)
            {
                removed.Add(worktree.Ref);
            }
            else if (!string.Equals(gone.Error.Code, SindriErrors.WorktreeUnknown.Code, StringComparison.Ordinal))   // why: a tree somebody else removed meanwhile is gone too, so it doesn't stop the card
            {
                return gone.Error;
            }
        }

        return removed;
    }

    private static bool Serves(WorktreeRow row, BoardCardRow card, string pr)
    {
        var samePull = BoardPr.TryParse(row.PrimaryPr, out var repo, out var number) && string.Equals(BoardPr.Format(repo, number), pr, StringComparison.Ordinal);
        return row.Card is { } held ? held == card.Id && (samePull || row.PrimaryPr is null) : samePull;
    }
}
