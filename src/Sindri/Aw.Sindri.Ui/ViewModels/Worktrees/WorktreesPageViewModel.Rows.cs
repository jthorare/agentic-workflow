using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The rows across re-reads (<see cref="WorktreesPageViewModel"/>, continued).
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    private void ShowRows(IReadOnlyList<WorktreeView> worktrees)
    {
        var before = new Dictionary<string, WorktreeRowViewModel>(StringComparer.Ordinal);
        foreach (var row in Rows)
        {
            _ = before.TryAdd(row.View.Path, row);
        }

        Patch.To(Rows, [.. worktrees.Select(worktree => RowFor(worktree, before))]);
    }

    // The row already shown when nothing about the worktree changed; else a new one, which still asks, or is still busy, as the old one was.
    private WorktreeRowViewModel RowFor(WorktreeView worktree, Dictionary<string, WorktreeRowViewModel> before)
    {
        if (before.Remove(worktree.Path, out var old) && old.View == worktree)
        {
            return old;
        }

        var row = new WorktreeRowViewModel(worktree, Remove, session => OpenSession?.Invoke(session));
        if (worktree.WorktreeId is { } id && _removing.Contains(id))
        {
            row.Sending();
        }
        else if (old is { IsConfirming: true })
        {
            row.AskRemove();
        }

        return row;
    }

    private WorktreeRowViewModel? RowOf(string worktreeId) =>
        Rows.FirstOrDefault(r => string.Equals(r.View.WorktreeId, worktreeId, StringComparison.Ordinal));
}
