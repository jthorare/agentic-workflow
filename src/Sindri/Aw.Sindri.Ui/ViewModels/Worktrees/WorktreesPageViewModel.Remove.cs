using Aw.Kernel;
using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The per-row Remove, Esc, and what the page says and focuses afterwards (<see cref="WorktreesPageViewModel"/>, continued).
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    /// <summary>Esc: backs out of the focused row's question, else of the sweep's, else of another row's. A row whose remove is on its way has none to back out of.</summary>
    /// <param name="focused">The row that holds keyboard focus, when one does.</param>
    /// <returns>True when a question was open.</returns>
    internal bool Escape(WorktreeRowViewModel? focused = null)
    {
        var row = focused is { IsConfirming: true, IsSending: false } ? focused : null;
        if (row is null && Phase == SweepPhase.Asking)
        {
            KeepSweep();
            return true;
        }

        row ??= Rows.FirstOrDefault(static r => r is { IsConfirming: true, IsSending: false });
        if (row is null)
        {
            return false;
        }

        row.Keep();
        Focus(row);
        return true;
    }

    // A remove: the list is read again whatever the answer (a timed-out one may have worked). The API's refusal shows in the banner; one that worked moves focus to the row that took its place.
    private async Task Remove(WorktreeRowViewModel row, CancellationToken cancellationToken)
    {
        if (_url is not { } url || row.View.WorktreeId is not { Length: > 0 } id || !_removing.Add(id))
        {
            return;
        }

        (NoteText, ErrorText, ErrorCode) = (string.Empty, string.Empty, string.Empty);
        var at = Rows.IndexOf(row);
        Result<RemovedWorktree> removed;
        try
        {
            removed = await _api.RemoveWorktree(url, id, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _removing.Remove(id);
            RowOf(id)?.Answered();   // before the read: a replaced row must not ask again
            row.Answered();
        }

        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (removed.IsError)
        {
            Fail(Labels.WorktreeRemoveFailed, removed.Error);
            Focus(RowOf(id));
            return;
        }

        Report(Labels.WorktreeRemoved(row.TitleText));
        Focus(Rows.Count == 0 ? null : Rows[Math.Clamp(at, 0, Rows.Count - 1)]);
    }

    // After a failed re-read its failed text stands, and the result is still said.
    private void Report(string text)
    {
        if (ShowRetry)
        {
            Announce(text);
            return;
        }

        Say(text);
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
