using Aw.Sindri.Contracts.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>The rows of the Worktrees page (<see cref="WorktreesPageViewModel"/>, continued; issue 7118): a read changes only what changed.</summary>
internal sealed partial class WorktreesPageViewModel
{
    /// <summary>The list's name for a screen reader: "410 worktrees". Only the rows near the visible part have controls, so it can't count them itself.</summary>
    public string RowsName { get; private set => Set(ref field, value); } = Labels.WorktreesCount(0);

    // why: a new row object means new controls, and building those for a few hundred rows held the UI thread for seconds and lost the press under the pointer (#7118).
    // So a worktree that is still listed keeps its row, and with it an open question; only what came, went or moved changes the collection.
    private void ShowRows(IReadOnlyList<WorktreeView> worktrees)
    {
        var listed = worktrees.Select(static w => (w.WorktreeId, w.Path)).ToHashSet();
        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (!listed.Contains((Rows[i].View.WorktreeId, Rows[i].View.Path)))
            {
                Rows.RemoveAt(i);
            }
        }

        for (var i = 0; i < worktrees.Count; i++)
        {
            var at = i;
            while (at < Rows.Count && !Rows[at].IsFor(worktrees[i]))
            {
                at++;
            }

            if (at == Rows.Count)
            {
                Rows.Insert(i, Row(worktrees[i]));
                continue;
            }

            if (at != i)
            {
                Rows.Move(at, i);
            }

            Rows[i].Update(worktrees[i]);
        }

        while (Rows.Count > worktrees.Count)
        {
            Rows.RemoveAt(Rows.Count - 1);
        }

        NumberRows();
    }

    private void NumberRows()
    {
        RowsName = Labels.WorktreesCount(Rows.Count);
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].Place = Labels.WorktreePlace(i + 1, Rows.Count);
        }
    }
}
