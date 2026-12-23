using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.ViewModels.Resources;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The Worktrees page (boards PR 4, D13): every tracked worktree and the ones nobody tracks, with disk use and the per-repo cap when the API serves them. Sweep runs a dry run first
/// and asks Confirm or Keep before anything is removed; Remove asks per row. Neither is ever forced: a worktree with changes stays, and the page says so (SND-WT-004).
/// </summary>
internal sealed partial class WorktreesPageViewModel : ObservableObject
{
    private readonly ISindriApi _api;
    private readonly TimeProvider _clock;
    private readonly HashSet<string> _removing = new(StringComparer.Ordinal);
    private static readonly TimeSpan _rereadEvery = TimeSpan.FromSeconds(2);

    private Uri? _url;
    private bool _retrying;
    private bool _rereading;

    /// <summary>The page over its port.</summary>
    /// <param name="api">The API.</param>
    /// <param name="clock">The clock the re-reads wait on; the system's when none is given.</param>
    internal WorktreesPageViewModel(ISindriApi api, TimeProvider? clock = null)
    {
        (_api, _clock) = (api, clock ?? TimeProvider.System);
    }

    /// <summary>Raised when keyboard focus should move: to <see cref="FocusTarget"/>, or to the Sweep button when that is null.</summary>
    internal event EventHandler? FocusRequested;

    /// <summary>The worktrees, as the API orders them: tracked first.</summary>
    public ObservableCollection<WorktreeRowViewModel> Rows { get; } = [];

    /// <summary>The row focus goes to after a remove (the next one, or the last when the removed row was the last); null for the Sweep button.</summary>
    internal WorktreeRowViewModel? FocusTarget { get; private set; }

    /// <summary>Opens a bound session (Open in Rex); set by the shell.</summary>
    internal Action<string>? OpenSession { get; set; }

    /// <summary>True when the list is empty.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>The sentence for an empty list.</summary>
    public string EmptyText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>What the last remove or sweep did ("Removed 2 worktrees."); empty before any.</summary>
    public string NoteText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNote));
        }
    } = string.Empty;

    /// <summary>True when there is a note.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary>The error banner: why a remove or a sweep was refused or failed; empty when none.</summary>
    public string ErrorText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasError));
        }
    } = string.Empty;

    /// <summary>True when the error banner shows.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>The code of the error the banner shows ("SND-WT-004"); empty when none.</summary>
    public string ErrorCode { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the first read failed and there are no rows to show.</summary>
    public bool IsFailed { get; private set => Set(ref field, value); }

    /// <summary>The sentence for a failed read.</summary>
    public string FailedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a retry is offered.</summary>
    public bool ShowRetry { get; private set => Set(ref field, value); }

    /// <summary>"3 worktrees", or "3 tracked · 2 untracked" when git lists ones nobody tracks; empty until the first list.</summary>
    public string Head { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Disk use 3.4 GB"; empty when no size was served.</summary>
    public string DiskText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasDisk));
        }
    } = string.Empty;

    /// <summary>True when the disk line shows.</summary>
    public bool HasDisk => DiskText.Length > 0;

    /// <summary>The cap banner ("Active worktrees: agentic-workflow 12/12"); empty when no cap was served.</summary>
    public string CapText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasCap));
        }
    } = string.Empty;

    /// <summary>True when the cap banner shows.</summary>
    public bool HasCap => CapText.Length > 0;

    /// <summary>True when a repo holds as many tracked worktrees as the cap allows.</summary>
    public bool IsAtCap { get; private set => Set(ref field, value); }

    /// <summary>The line above the list that says how many worktrees were not read in time; empty when all were.</summary>
    public string NotReadText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNotRead));
        }
    } = string.Empty;

    /// <summary>True when a worktree was not read in time: the line and its Try again show.</summary>
    public bool HasNotRead => NotReadText.Length > 0;

    /// <summary>True until the first answer.</summary>
    public bool IsReading { get; private set => Set(ref field, value); } = true;

    /// <summary>True while the page is the one shown.</summary>
    internal bool IsActive { get; private set; }

    /// <summary>The read made when the page was shown.</summary>
    internal Task CatchUp { get; private set; } = Task.CompletedTask;

    /// <summary>The reads made while a shown row is being removed.</summary>
    internal Task Reread { get; private set; } = Task.CompletedTask;

    private bool HasRemoving => Rows.Any(static r => r.IsRemoving);

    /// <summary>What the polite live region says: the result of the last sweep or remove. Never empty.</summary>
    public string Announcement { get; private set => Set(ref field, value); } = Labels.WorktreesPage;

    /// <summary>True once there is a result to say, so the region's resting words are never read.</summary>
    public bool IsAnnouncing { get; private set => Set(ref field, value); }

    /// <summary>The Try again button's words: "Reading worktrees…" while its read is on its way, in the button so the rows under it don't move.</summary>
    public string RetryText { get; private set => Set(ref field, value); } = Labels.TryAgain;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The page's name.</summary>
    public string Title => Labels.WorktreesPage;

    /// <summary>What the page is for, in one line.</summary>
    public string Purpose => Labels.WorktreesPurpose;

    /// <summary>"Reading worktrees…" until the first answer.</summary>
    public string ReadingText => Labels.ReadingWorktrees;
#pragma warning restore CA1822, MA0041

    /// <summary>Reads again after a failed read, or one that left worktrees out, and says so while it does: such a read takes up to 20 s. A second press while it reads does nothing.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the list is shown.</returns>
    internal async Task Retry(CancellationToken cancellationToken)
    {
        if (_url is not { } url || _retrying)
        {
            return;
        }

        (_retrying, RetryText) = (true, Labels.ReadingWorktrees);
        try
        {
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            (_retrying, RetryText) = (false, Labels.TryAgain);
        }
    }

    /// <summary>The control plane connected or an event came: remembers where the API is, and reads only while the page is shown.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the list is shown.</returns>
    internal Task Connected(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return IsActive ? Refresh(url, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>The page was shown or hidden. Becoming the page shown reads at once.</summary>
    /// <param name="shown">True while Worktrees is the page.</param>
    internal void SetShown(bool shown)
    {
        var was = IsActive;
        IsActive = shown;
        if (shown && !was && _url is { } url)
        {
            CatchUp = Refresh(url, CancellationToken.None);
        }
    }

    /// <summary>Reads the list: one row per worktree. A row that was asking "Remove?" still asks after the read.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the list is shown.</returns>
    internal async Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        var read = await _api.ListWorktrees(url, cancellationToken).ConfigureAwait(true);
        IsReading = false;
        if (read.IsError)
        {
            // the last good rows stay under the failed text; an earlier "Removed 2" is not left standing over them
            (IsFailed, FailedText, ShowRetry, NoteText, NotReadText) = (Rows.Count == 0, Labels.WorktreesFailed(read.Error), true, string.Empty, string.Empty);
            return;
        }

        (IsFailed, FailedText, ShowRetry) = (false, string.Empty, false);
        // the reads made during a remove leave unchanged rows alone, so keyboard focus is not lost every two seconds
        if (!_rereading || !read.Value.Worktrees.SequenceEqual(Rows.Select(static r => r.View)))
        {
            ShowRows(read.Value.Worktrees);
        }

        ShowSummary(read.Value);
        if (!_rereading && IsActive && HasRemoving)
        {
            Reread = RereadWhileRemoving();
        }
    }

    private void ShowRows(IReadOnlyList<WorktreeView> worktrees)
    {
        // a row whose remove is on its way is not asked again: its answer clears the question on the row it was sent from (#5199)
        var asking = Rows.Where(r => r.IsConfirming && !(r.View.WorktreeId is { } id && _removing.Contains(id))).Select(static r => r.View.Path).ToHashSet(StringComparer.Ordinal);
        Rows.Clear();
        foreach (var worktree in worktrees)
        {
            var row = new WorktreeRowViewModel(worktree, Remove, session => OpenSession?.Invoke(session));
            Rows.Add(row);
            if (asking.Contains(worktree.Path))
            {
                row.AskRemove();
            }
        }
    }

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

    private void ShowSummary(WorktreeList list)
    {
        IsEmpty = Rows.Count == 0 && list.UnreadRepos is not { Count: > 0 };
        var untracked = Rows.Count(static r => !r.View.Tracked);
        Head = Labels.WorktreesHead(Rows.Count - untracked, untracked);
        NotReadText = Labels.WorktreesNotRead(Rows.Count(static r => r.View.NotRead && !r.IsRemoving), list.UnreadRepos);
        EmptyText = IsEmpty ? Labels.WorktreesEmpty : string.Empty;
        DiskText = Rows.Any(static r => r.View.DiskBytes is not null) ? Labels.WorktreesDisk(ByteSize.Format(Rows.Sum(static r => r.View.DiskBytes ?? 0))) : string.Empty;
        ShowCap(list.Cap);
    }

    // Each repo's tracked worktrees whose folder exists (what 'worktree create' counts) against the cap, the fullest first; nothing when the API serves no cap.
    private void ShowCap(int? cap)
    {
        if (cap is not > 0)
        {
            (CapText, IsAtCap) = (string.Empty, false);
            return;
        }

        var repos = Rows.Where(static r => r.View is { Tracked: true, Missing: false }).GroupBy(static r => r.View.Repo, StringComparer.Ordinal)
            .Select(static g => (Repo: g.Key, Used: g.Count())).OrderByDescending(static r => r.Used).ThenBy(static r => r.Repo, StringComparer.Ordinal).ToList();
        IsAtCap = repos.Exists(r => r.Used >= cap.Value);
        CapText = repos.Count == 0 ? string.Empty : Labels.WorktreeCap(repos.Select(r => Labels.WorktreeCapOf(r.Repo, r.Used, cap.Value)), IsAtCap);
    }
}
