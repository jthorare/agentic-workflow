using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>Home as rows, continued: the row keys (peek, open, actions, back), the read states (loading, failed, stale) and the Snoozed toggle (home spec §5.3, §7.3, §7.4).</summary>
internal sealed partial class HomeRowsViewModel
{
    /// <summary>The Retry button's word.</summary>
    public static string RetryText => Labels.HomeRetry;

    /// <summary>The loading line's words.</summary>
    public static string LoadingText => Labels.HomeLoading;

    /// <summary>True until the first read answers.</summary>
    public bool IsLoading
    {
        get;
        private set => Set(ref field, value);
    } = true;

    /// <summary>The failed-read line, or null while the last read worked.</summary>
    public string? FailedLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The banner over rows from a page the API marked degraded, or null.</summary>
    public string? StaleText
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>True when snoozed rows show with the open ones.</summary>
    public bool ShowSnoozed
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The snoozed toggle's words, such as "Snoozed (1)".</summary>
    public string SnoozedText
    {
        get;
        private set => Set(ref field, value);
    } = Labels.HomeSnoozedToggle(0);

    /// <summary>The row the peek shows, or null while it is closed.</summary>
    public HomeRowItem? Peeked
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsPeeking));
            OnChanged(nameof(PeekTitle));
            OnChanged(nameof(PeekId));
            OnChanged(nameof(PeekFields));
        }
    }

    /// <summary>True while the peek is open.</summary>
    public bool IsPeeking => Peeked is not null;

    /// <summary>The peek's title.</summary>
    public string? PeekTitle => Peeked?.Title;

    /// <summary>The peek's display id.</summary>
    public string? PeekId => Peeked?.Id;

    /// <summary>The peek's fields: the row's facts, each under its word.</summary>
    public IReadOnlyList<PeekField> PeekFields => Peeked is null ? [] : [.. Peeked.Facts.Select(f => new PeekField(Labels.HomeFactLabel(f.Key), f.Value.Text))];

    /// <summary>Raised when a row asks to open.</summary>
    public event EventHandler<HomeRowEventArgs>? OpenRequested;

    /// <summary>Raised when a row asks for its actions (the `.` key); the menu itself is the next PR's.</summary>
    public event EventHandler<HomeRowEventArgs>? ActionsRequested;

    /// <summary>Raised when Retry is pressed.</summary>
    public event EventHandler? RetryRequested;

    /// <summary>Opens the peek on a row; a tap on the row it shows closes it, a held key never does.</summary>
    /// <param name="row">The cursor row, or null when the list has none.</param>
    /// <param name="hold">True when a held key keeps the peek open.</param>
    internal void Peek(HomeRowItem? row, bool hold = false)
    {
        if (row is not null)
        {
            Peeked = !hold && Peeked is { } shown && string.Equals(shown.Key, row.Key, StringComparison.Ordinal) ? null : row;
        }
    }

    /// <summary>Asks to open a row.</summary>
    /// <param name="row">The cursor row, or null when the list has none.</param>
    internal void Open(HomeRowItem? row)
    {
        if (row is not null)
        {
            OpenRequested?.Invoke(this, new HomeRowEventArgs(row));
        }
    }

    /// <summary>Asks for a row's actions.</summary>
    /// <param name="row">The cursor row, or null when the list has none.</param>
    internal void Actions(HomeRowItem? row)
    {
        if (row is not null)
        {
            ActionsRequested?.Invoke(this, new HomeRowEventArgs(row));
        }
    }

    /// <summary>Goes back one layer: closes the peek when it is open.</summary>
    internal void Back() => Peeked = null;

    /// <summary>Asks for another read.</summary>
    internal void Retry() => RetryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>A read failed: the failed line shows over the rows the page already holds.</summary>
    internal void MarkFailed()
    {
        IsLoading = false;
        FailedLine = Labels.HomeReadFailed;
        EmptyLine = null;   // a failed read is never "nothing waiting" (spec §7.3)
    }

    /// <summary>Shows or hides the snoozed rows.</summary>
    /// <param name="on">True to list snoozed rows with the open ones.</param>
    internal void SetSnoozed(bool on)
    {
        ShowSnoozed = on;
        Fill();
    }

    private void ShowRead(HomeView page)
    {
        IsLoading = false;
        FailedLine = null;
        StaleText = page.Degraded.Count == 0 ? null : string.Join("; ", page.Degraded.Select(d => d.Detail));
    }
}
