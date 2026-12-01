using Aw.Sindri.Ui.ViewModels.Rows;

#pragma warning disable CS0067 // why: the red commit stubs raise nothing yet

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>Home as rows, continued: the row keys (peek, open, actions, back), the read states (loading, failed, stale) and the Snoozed toggle (home spec §5.3, §7.3, §7.4).</summary>
internal sealed partial class HomeRowsViewModel
{
    /// <summary>The Retry button's word.</summary>
    public static string RetryText => Labels.HomeRetry;

    /// <summary>The loading line's words.</summary>
    public static string LoadingText => Labels.HomeLoading;

    /// <summary>True until the first read answers.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>The failed-read line, or null while the last read worked.</summary>
    public string? FailedLine { get; private set; }

    /// <summary>The banner over rows from a page the API marked degraded, or null.</summary>
    public string? StaleText { get; private set; }

    /// <summary>True when snoozed rows show with the open ones.</summary>
    public bool ShowSnoozed { get; private set; }

    /// <summary>The snoozed toggle's words, such as "Snoozed (1)".</summary>
    public string SnoozedText { get; private set; } = string.Empty;

    /// <summary>The row the peek shows, or null while it is closed.</summary>
    public HomeRowItem? Peeked { get; private set; }

    /// <summary>True while the peek is open.</summary>
    public bool IsPeeking => Peeked is not null;

    /// <summary>The peek's title.</summary>
    public string? PeekTitle => Peeked?.Title;

    /// <summary>The peek's display id.</summary>
    public string? PeekId => Peeked?.Id;

    /// <summary>The peek's fields.</summary>
    public IReadOnlyList<PeekField> PeekFields => [];

    /// <summary>Raised when a row asks to open.</summary>
    public event EventHandler<HomeRowEventArgs>? OpenRequested;

    /// <summary>Raised when a row asks for its actions.</summary>
    public event EventHandler<HomeRowEventArgs>? ActionsRequested;

    /// <summary>Raised when Retry is pressed.</summary>
    public event EventHandler? RetryRequested;

    internal void Peek(HomeRowItem? row) => throw new NotSupportedException();

    internal void Open(HomeRowItem? row) => throw new NotSupportedException();

    internal void Actions(HomeRowItem? row) => throw new NotSupportedException();

    internal void Back() => throw new NotSupportedException();

    internal void Retry() => throw new NotSupportedException();

    internal void MarkFailed() => throw new NotSupportedException();

    internal void SetSnoozed(bool on) => throw new NotSupportedException();
}
