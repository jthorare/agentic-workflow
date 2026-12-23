namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The reads while a remove runs (<see cref="WorktreesPageViewModel"/>, continued).
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    private static readonly TimeSpan _rereadEvery = TimeSpan.FromSeconds(2);

    private bool _rereading;

    /// <summary>The reads made while a shown row is being removed.</summary>
    internal Task Reread { get; private set; } = Task.CompletedTask;

    private bool HasRemoving => Rows.Any(static r => r.IsRemoving);

    // why: a repo without a usable origin records no event when a remove ends, so nothing else would make the page read again
    private async Task RereadWhileRemoving()
    {
        _rereading = true;
        try
        {
            while (IsActive && _url is { } url && HasRemoving)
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
