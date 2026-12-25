namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The reads while a remove runs or a row is not read yet (<see cref="WorktreesPageViewModel"/>, continued).
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    private static readonly TimeSpan _rereadEvery = TimeSpan.FromSeconds(2);

    private const int PendingReads = 30;   // a minute: a tree that stays unread after that waits for the next event

    private bool _rereading;
    private bool _pendingRepos;

    /// <summary>The reads made while a shown row is being removed or not read yet.</summary>
    internal Task Reread { get; private set; } = Task.CompletedTask;

    private bool HasRemoving => Rows.Any(static r => r.IsRemoving);

    // why: a repo without a usable origin records no event when a remove ends, so nothing else would make the page read again
    private bool HasPending => _pendingRepos || Rows.Any(static r => r.View.Pending);

    private async Task RereadWhileWaiting()
    {
        _rereading = true;
        try
        {
            for (var reads = 0; IsActive && _url is { } url && (HasRemoving || (HasPending && reads < PendingReads)); reads++)
            {
                await Task.Delay(_rereadEvery, _clock, CancellationToken.None).ConfigureAwait(true);
                if (IsActive)
                {
                    await Refresh(url, CancellationToken.None).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            _rereading = false;
        }
    }
}
