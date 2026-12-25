using Aw.Kernel;
using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The per-row Remove, Esc, and what the page says and focuses afterwards (<see cref="WorktreesPageViewModel"/>, continued).
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    /// <summary>Esc: backs out of the sweep's question, else out of a row's.</summary>
    /// <returns>True when a question was open.</returns>
    internal bool Escape()
    {
        if (Phase == SweepPhase.Asking)
        {
            KeepSweep();
            return true;
        }

        if (Rows.FirstOrDefault(static r => r.IsConfirming) is { } row)
        {
            row.Keep();
            Focus(row);
            return true;
        }

        return false;
    }

    // Remove was pressed. The row may come from memory, so the question is asked on what git says now: a person must not delete on an old "clean".
    private async Task Ask(WorktreeRowViewModel row, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        (NoteText, ErrorText, ErrorCode) = (string.Empty, string.Empty, string.Empty);
        var read = await _api.ReadWorktrees(url, row.View.Repo, cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            Fail(Labels.WorktreeRemoveFailed, read.Error);
            return;
        }

        // why by id: a list read that ended meanwhile made new rows, and the question still belongs on this tree's row, where the person looks
        var at = Rows.Select(static (r, i) => (r, i)).Where(p => string.Equals(p.r.View.WorktreeId, row.View.WorktreeId, StringComparison.Ordinal)).Select(static p => (int?)p.i).FirstOrDefault() ?? -1;
        var now = read.Value.Worktrees.FirstOrDefault(w => string.Equals(w.WorktreeId, row.View.WorktreeId, StringComparison.Ordinal));
        if (at < 0 || now is null)
        {
            await Refresh(url, cancellationToken).ConfigureAwait(true);   // the tree is gone
            return;
        }

        var fresh = Row(now);
        Rows[at] = fresh;
        fresh.AskRemove();
        Focus(fresh);
    }

    // A remove: the API's refusal keeps the row and shows in the banner; one that worked reads the list again and moves focus to the row that took its place.
    private async Task Remove(WorktreeRowViewModel row, CancellationToken cancellationToken)
    {
        if (_url is not { } url || row.View.WorktreeId is not { Length: > 0 } id)
        {
            return;
        }

        if (!_removing.Add(id))
        {
            return;   // this worktree's remove is already on its way
        }

        (NoteText, ErrorText, ErrorCode) = (string.Empty, string.Empty, string.Empty);
        Result<RemovedWorktree> removed;
        try
        {
            removed = await _api.RemoveWorktree(url, id, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _removing.Remove(id);
        }

        if (removed.IsError)
        {
            Fail(Labels.WorktreeRemoveFailed, removed.Error);
            Focus(row);
            return;
        }

        var at = Rows.IndexOf(row);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (!ShowRetry)
        {
            Say(Labels.WorktreeRemoved(row.TitleText));
        }

        Focus(Rows.Count == 0 ? null : Rows[Math.Clamp(at, 0, Rows.Count - 1)]);
    }

    private void Fail(string lead, Error error)
    {
        (ErrorText, ErrorCode) = (Labels.WorktreeRefused(lead, error), error.Code);
        Announce(ErrorText);
    }

    private void Say(string text)
    {
        NoteText = text;
        Announce(text);
    }

    // The same words twice are still said twice: the region goes quiet, takes the words, then speaks.
    private void Announce(string text)
    {
        IsAnnouncing = false;
        Announcement = text;
        IsAnnouncing = true;
    }

    private void Focus(WorktreeRowViewModel? row)
    {
        FocusTarget = row;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }
}
