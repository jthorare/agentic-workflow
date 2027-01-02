using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The Work page's board (boards spec PR 4, D14): the Board | List switcher and its remembered pick, the picked board's columns and cards as GET /sindri/boards/{board}
/// composes them, and the metrics strip with the "PRs left behind (N)" pill that filters the board to the open-PR radar. The count is the served one; the buckets beside it
/// are counted from the cards shown. The board is read only while Work shows it. <see cref="UiPreferences.BoardHubEnabled"/> off is the rollback: no switcher, the list only.
/// </summary>
internal sealed partial class BoardHubViewModel : ObservableObject, IDisposable
{
    private static readonly string[] _layoutProperties = [nameof(IsBoard), nameof(IsList), nameof(IsWall), nameof(IsEnabled), nameof(IsWallEnabled), nameof(IsSwitcherVisible)];

    private readonly ISindriApi _api;
    private readonly Preferences _preferences;
    private readonly ITerminalConnector? _connector;
    private readonly TimeProvider _clock;
    private readonly BoardCardPorts _ports;
    private readonly Dictionary<(int Kind, string Id), BoardCardViewModel> _cards = [];
    private IReadOnlyList<string> _boardColumns = [];
    private Uri? _url;
    private string? _board;   // the board picked, or the first one
    private string? _drawn;   // the board whose cards are drawn
    private string? _shown;   // the signature of the board last drawn: an event that changed nothing on it redraws nothing, so an open popover and the focus stay
    private string _layout = UiPreferences.ListLayout;
    private int _reads;   // counts the reads asked for
    private CancellationTokenSource? _shownCts;
    private CancellationTokenSource? _followUpCts;

    /// <summary>The board over its ports.</summary>
    /// <param name="api">The API.</param>
    /// <param name="preferences">The app's local preferences: the rollback flag and the switcher's pick.</param>
    /// <param name="launcher">Opens a PR's link; none opens nothing.</param>
    /// <param name="connector">Opens a live terminal stream for inline Peek; none shows an honest unavailable status.</param>
    /// <param name="clock">Clock for live workflow run elapsed times and heartbeat staleness; defaults to <see cref="TimeProvider.System"/>.</param>
    internal BoardHubViewModel(ISindriApi api, Preferences preferences, ILauncher? launcher = null, ITerminalConnector? connector = null, TimeProvider? clock = null)
    {
        (_api, _preferences, _connector, _clock) = (api, preferences, connector, clock ?? TimeProvider.System);
        LinkLaunch = new LinkLaunch(launcher ?? NullLauncher.Instance);
        EvidenceLaunch = new LinkLaunch(launcher ?? NullLauncher.Instance);
        PeekTerminal.Acts = new Agents.TerminalCardActs(Agents.TerminalCardActs.Rex(api, () => _url));
        DetailTerminal.Acts = PeekTerminal.Acts;
        _ports = new BoardCardPorts(
            FocusRex,
            (link, ct) => launcher is null ? Task.FromResult(false) : LinkLaunch.Open(link, ct),
            StartCardAsync,
            MoveCardAsync,
            SetCardHandsOffAsync,
            SelectCard,
            OpenPeek,
            RunCardWorkflowAsync,
            FocusRexSession,
            RequestOpenWorkflowRun,
            _clock,
            RemoveCardAsync,
            RerunFailedStepAsync, AnswerCardQuestionAsync, ReadQuestionAgain, PullsOf, RequestReview);
        WirePeekTerminal();
        WireDetailTerminal();
    }

    /// <summary>Opens a card's PR link and keeps the system's answer; <see cref="LinkLaunch.FailedText"/> is the line the board shows after a refusal.</summary>
    public LinkLaunch LinkLaunch { get; }

    /// <summary>The control that opens the Connections page was pressed.</summary>
    internal event EventHandler? ConnectRequested;

    /// <summary>True while the board hub is enabled (BoardHubEnabled).</summary>
    public bool IsEnabled { get; private set; } = true;

    /// <summary>True while the Live Wall segment is enabled (WallViewEnabled).</summary>
    public bool IsWallEnabled { get; private set; } = true;

    /// <summary>True when at least one alternate layout (Board or Wall) is enabled so the Work switcher shows.</summary>
    public bool IsSwitcherVisible => IsEnabled || IsWallEnabled;

    /// <summary>True when Work shows the board.</summary>
    public bool IsBoard => IsEnabled && string.Equals(_layout, UiPreferences.BoardLayout, StringComparison.Ordinal);

    /// <summary>True when Work shows the live Wall (boards spec PR 12).</summary>
    public bool IsWall => IsWallEnabled && string.Equals(_layout, UiPreferences.WallLayout, StringComparison.Ordinal);

    /// <summary>True when Work shows its list.</summary>
    public bool IsList => !IsBoard && !IsWall;

    /// <summary>Returns the currently selected board id, or null when none has been read yet.</summary>
    internal string? CurrentBoardId() => _board;

    /// <summary>The columns, left to right: the board's own, then any column a card names that the board doesn't list.</summary>
    public ObservableCollection<BoardColumnViewModel> Columns { get; } = [];

    /// <summary>The radar buckets that hold a PR, with their counts.</summary>
    public ObservableCollection<BoardChip> Buckets { get; } = [];

    /// <summary>The board's name; empty before the first board is read.</summary>
    public string BoardName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True until the first answer.</summary>
    public bool IsReading { get; private set => Set(ref field, value); } = true;

    /// <summary>True when Sindri has no board.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>True when a board's columns are drawn.</summary>
    public bool HasBoard { get; private set => Set(ref field, value); }

    /// <summary>True when the read failed and there is no board to show.</summary>
    public bool IsFailed { get; private set => Set(ref field, value); }

    /// <summary>Why the last read failed; empty otherwise. Under a drawn board it is the stale note.</summary>
    public string FailedText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsStale));
        }
    } = string.Empty;

    /// <summary>True when the last read failed and the board drawn is the last good one.</summary>
    public bool IsStale => HasBoard && FailedText.Length > 0;

    /// <summary>"7 cards".</summary>
    public string CardsText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"3 PR only".</summary>
    public string PrOnlyText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>How many PRs are left behind, as served.</summary>
    public int LeftBehind { get; private set; }

    /// <summary>The radar pill: "PRs left behind (3)".</summary>
    public string LeftBehindText => Labels.BoardLeftBehind(LeftBehind);

    /// <summary>The radar pill's accessible name, with whether the filter is on.</summary>
    public string LeftBehindName => Labels.BoardLeftBehindName(LeftBehind, IsRadarOn);

    /// <summary>True when no PR is left behind: the pill is drawn quiet.</summary>
    public bool IsRadarMuted => LeftBehind == 0;

    /// <summary>True while the board shows only the PRs left behind.</summary>
    public bool IsRadarOn { get; private set; }

    /// <summary>True when the filter is on and no card passes it.</summary>
    public bool ShowsRadarEmpty => HasBoard && FiltersLeftBehind && VisibleCards == 0;

    /// <summary>How many cards the columns show under the filter.</summary>
    public int VisibleCards => Columns.Sum(static c => c.Cards.Count);

    /// <summary>True when the radar has no GitHub source it can use, or Sindri doesn't read the board's repo: the pill gives way to the call to action.</summary>
    public bool ShowsConnect { get; private set => Set(ref field, value); }

    /// <summary>The line beside the call to action when a GitHub source exists but isn't syncing, while the repo picked is read for the first time, or why that click failed; empty otherwise.</summary>
    public string SourceText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasSourceText));
        }
    } = string.Empty;

    /// <summary>True when there is a source line.</summary>
    public bool HasSourceText => SourceText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The switcher's Board side.</summary>
    public string BoardTabText => Labels.BoardLayout;

    /// <summary>The switcher's List side.</summary>
    public string ListTabText => Labels.ListLayout;

    /// <summary>The switcher's Wall side (boards spec PR 12).</summary>
    public string WallTabText => Labels.WallLayout;

    /// <summary>The switcher's accessible name.</summary>
    public string SwitchName => Labels.WorkLayoutSwitch;

    /// <summary>"Reading the board…".</summary>
    public string ReadingText => Labels.BoardReading;

    /// <summary>The sentence for no board.</summary>
    public string EmptyText => Labels.BoardNone;

    /// <summary>The sentence for a filter nothing passes.</summary>
    public string RadarEmptyText => Labels.BoardRadarEmpty;

    /// <summary>The Try again button's words.</summary>
    public string RetryText => Labels.TryAgain;
#pragma warning restore CA1822, MA0041

    /// <summary>True while Work shows the board.</summary>
    internal bool IsActive { get; private set; }

    /// <summary>The read made when the board was shown or picked.</summary>
    internal Task CatchUp { get; private set; } = Task.CompletedTask;

    /// <summary>The radar pill: shows only the PRs left behind, or every card again.</summary>
    internal void ToggleRadar() => SetRadar(!IsRadarOn);

    /// <summary>Turns the radar filter on or off.</summary>
    /// <param name="on">True to show only the PRs left behind.</param>
    internal void SetRadar(bool on)
    {
        if (IsRadarOn == on)
        {
            return;
        }

        IsRadarOn = on;
        ApplyFilters();

        Changed(nameof(IsRadarOn), nameof(LeftBehindName), nameof(VisibleCards), nameof(ShowsRadarEmpty));
    }

    /// <summary>The control plane connected or an event came: remembers where the API is, and reads only while the board is shown.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the board is shown.</returns>
    internal Task Connected(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return IsActive ? ReadForEvent(url, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>The board was shown or hidden. Becoming shown reads at once; leaving cancels any in-flight read.</summary>
    /// <param name="shown">True while Work shows the board.</param>
    internal void SetShown(bool shown)
    {
        var was = IsActive;
        IsActive = shown;
        WatchSessions(shown && !was);
        if (shown && !was && _url is { } url)
        {
            CancelShown();
            _shownCts = new CancellationTokenSource();
            CatchUp = CatchUpRead(url, _shownCts.Token);
        }
        else if (!shown)
        {
            DropOlderAnswers();
            (_linked, KeysFor) = (null, null);   // a link that waits for a read is let go with the page
            CancelShown();
            CancelFollowUpRefresh();
            StopWatchingSessions();
        }
    }

    /// <summary>Cancels any in-flight board read and inline peek terminal session.</summary>
    public void Dispose()
    {
        CancelShown();
        CancelFollowUpRefresh();
        StopWatchingSessions();
        _laterCts?.Dispose();
        _peekSessionEnds?.Cancel();
        _peekSessionEnds?.Dispose();
        _peekSessionEnds = null;
        StopDetailSession();
    }

    private void CancelShown()
    {
        _shownCts?.Cancel();
        _shownCts?.Dispose();
        _shownCts = null;
    }

    private async Task CatchUpRead(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // navigated away or picked another board
        }
    }

    /// <summary>Reads again after a failed read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the board is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Refresh(url, cancellationToken) : Task.CompletedTask;

    private void Changed(params string[] names)
    {
        foreach (var name in names)
        {
            OnChanged(name);
        }
    }
}
