namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): what the Delete confirm remembers per workflow (#4593).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    // the workflows whose delete is on the way. One delete never turns off another workflow's Delete (#4593)
    private readonly HashSet<string> _deleting = new(StringComparer.Ordinal);

    // true when the pause form came from Sindri's 114 answer and not from the list's row: the row may be behind (#4593)
    private bool _deleteSaidActive;

    // true once this confirm's own Pause turned the workflow off: a 115 refusal after it says "It is off now." (#4593)
    private bool _deletePausedHere;

    /// <summary>True while the open workflow's delete is on the way: the red button shows "Deleting…" and is off, and a second press does nothing.</summary>
    public bool IsDeleting => _deleting.Contains(Runs.Slug);

    private void SetDeleting(string slug, bool deleting)
    {
        _ = deleting ? _deleting.Add(slug) : _deleting.Remove(slug);
        NotifyDeleting();
    }

    // A delete landed. A notice still there is another delete's that was on the way at the same time (a notice goes when a workflow opens), so it is kept: each delete
    // has its line, a line about resources that stayed goes first, and the box keeps its attention look when any line needs action (#4659).
    private void AddDeletedNotice(string text, bool needsAction)
    {
        DeletedNoticeText = !HasDeletedNotice ? text
            : needsAction && !DeletedNoticeNeedsAction ? text + "\n" + DeletedNoticeText
            : DeletedNoticeText + "\n" + text;
        DeletedNoticeNeedsAction |= needsAction;
    }

    private void NotifyDeleting()
    {
        OnChanged(nameof(IsDeleting));
        OnChanged(nameof(DeleteYesText));
        OnChanged(nameof(CanConfirmDelete));
        OnChanged(nameof(CanCloseDelete));
    }

    /// <summary>
    /// The active form's Pause: pauses the workflow, then shows the off form in place. The owner still presses Delete. After a 114 on a row that still says off, the list is
    /// read again first; when it still says off, nothing is sent and the confirm says why.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the form is shown.</returns>
    internal async Task PauseFromDelete(CancellationToken cancellationToken)
    {
        if (!IsDeleteActiveForm || !await RowSaysActive(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        DeleteNoteText = string.Empty;
        var slug = Runs.Slug;
        var wasActive = OpenRow is { IsActive: true };
        await Pause(cancellationToken).ConfigureAwait(true);
        if (string.Equals(Runs.Slug, slug, StringComparison.Ordinal) && IsDeleteActiveForm && OpenRow is { IsActive: false })   // only the form of the workflow that was paused
        {
            SetDeleteForm(DeleteForm.Off);
            _deletePausedHere = wasActive;   // a row that was off before the press was not paused by it
        }
    }

    // Pause goes by the list's row. The pause form of a 114 can sit over a row that still says off: read the list again, and when the row is still off say so
    // instead of doing nothing (#4593). A pause form the row itself opened needs no read.
    private async Task<bool> RowSaysActive(CancellationToken cancellationToken)
    {
        if (!_deleteSaidActive || OpenRow is { IsActive: true } || _url is not { } url)
        {
            return true;
        }

        var (slug, read) = (Runs.Slug, _reads + 1);   // ReadList numbers its read: an answer whose number is no longer the newest was dropped
        await ReadList(url, cancellationToken).ConfigureAwait(true);
        if (!IsDeleteActiveForm || !string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            return false;   // the confirm closed, or another workflow's is open now: the press was not about it, so nothing is paused there
        }

        if (WhyNoPause(read) is not { } why)
        {
            return true;
        }

        DeleteNoteText = why;
        return false;
    }

    // Why Pause sends nothing after that read, or null when the row says active. The real reason, never "still off" for a list that was not read (#4659).
    private string? WhyNoPause(int read) =>
        read != _reads ? Labels.WfDeletePauseReplaced
        : IsFailed || IsUnreadable ? Labels.WfDeletePauseUnread
        : OpenRow is not { } row ? Labels.WfDeletePauseGone(Runs.Title)
        : row.IsActive ? null : Labels.WfDeletePauseStale(Runs.Title);
}
