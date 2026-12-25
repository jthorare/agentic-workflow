namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>The read states of <see cref="HomeRowsViewModel"/> (home spec §7.3, issue #4226): loading, failed read, refresh failure and page-cap truncation.</summary>
internal sealed partial class HomeRowsViewModel
{
    private bool _ownerCut;
    private bool _minionCut;

    /// <summary>The loading line before the first read answers.</summary>
    public static string LoadingText => Labels.HomeRowsLoading;

    /// <summary>The words of the Try again button.</summary>
    public static string RetryText => Labels.TryAgain;

    /// <summary>True before the first read succeeds or fails.</summary>
    public bool IsLoading => !IsLoaded && FailedLine is null;

    /// <summary>True once at least one read has succeeded.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>True when the first read failed and no read has succeeded yet.</summary>
    public bool HasReadError => !IsLoaded && FailedLine is not null;

    /// <summary>True when a refresh failed after an earlier read succeeded.</summary>
    public bool HasRefreshError => IsLoaded && RefreshFailedLine is not null;

    /// <summary>True while a read the user asked for with Try again runs.</summary>
    public bool IsRetrying
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>The failed first read line, or null.</summary>
    public string? FailedLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The failed refresh line shown above the old rows, or null.</summary>
    public string? RefreshFailedLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The line when the selected tab's queue stopped at the page cap with a cursor left, or null.</summary>
    public string? TruncatedLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Raised when the user presses Try again.</summary>
    internal event EventHandler? RetryRequested;

    /// <summary>Raised when a read succeeded, while the two Try again buttons still show, so the page can hand keyboard focus off first.</summary>
    internal event EventHandler? ReadLinesHiding;

    /// <summary>Asks the shell to read Home again.</summary>
    internal void RequestRetry() => RetryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Records that a read failed: before the first good read it shows a failed line; after one it keeps the old rows with a refresh line above them.</summary>
    /// <param name="reason">Why the read failed, or null.</param>
    internal void ReadFailed(string? reason = null)
    {
        var detail = OneLine(reason);
        if (IsLoaded)
        {
            RefreshFailedLine = Labels.HomeRowsRefreshFailed(detail);
        }
        else
        {
            FailedLine = Labels.HomeRowsFailed(detail);
        }

        NotifyReadState();
    }

    private void MarkLoaded()
    {
        IsLoaded = true;
        OnChanged(nameof(IsLoaded));   // why: the list shows first, so it can take the focus of a button that is about to hide
        ReadLinesHiding?.Invoke(this, EventArgs.Empty);
        FailedLine = null;
        RefreshFailedLine = null;
        NotifyReadState();
    }

    // The cap stops each queue on its own, so a tab speaks only of the queue it shows.
    private string? CutLine()
    {
        var minion = Split == HomeSplit.Minion;
        return (minion ? _minionCut : _ownerCut) ? Labels.HomeRowsTruncated(_open.Count(r => r.IsMinion == minion)) : null;
    }

    private void NotifyReadState()
    {
        OnChanged(nameof(IsLoading));
        OnChanged(nameof(IsLoaded));
        OnChanged(nameof(HasReadError));
        OnChanged(nameof(HasRefreshError));
    }

    private static string OneLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
