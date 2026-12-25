using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Live side-rail agent chat inside the right Card Detail Panel (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int DetailDefaultCols = 80;
    private const int DetailDefaultRows = 30;

    private CancellationTokenSource? _detailSessionEnds;
    private TerminalSession? _detailSession;
    private (int Cols, int Rows)? _detailFit;
    private TerminalAttention? _detailAttention;
    private string? _detailChatKey;
    private bool _showDetailProperties;

    /// <summary>Draws a terminal picture into the side-rail Card Detail chat pane, or clears it with null, when wired by the view.</summary>
    internal Action<TerminalGrid?>? DrawDetailFrame { get; set; }

    /// <summary>True when the selected card has a live terminal session to stream in the side rail.</summary>
    public bool HasDetailChat => SelectedCard is { HasLiveChatSession: true };

    // a terminal that takes typing: not one whose agent exited, whose session is gone or that can't be attached (issue 5956)
    private bool HasLiveTerminal => HasDetailChat && DetailTerminal.State is not (TerminalState.Ended or TerminalState.Gone or TerminalState.CantAttach);

    /// <summary>True while the side rail displays the selected card's live interactive agent chat.</summary>
    public bool ShowDetailChat => HasDetailChat && !_showDetailProperties;

    /// <summary>True while the side rail displays the selected card's metadata and notes form.</summary>
    public bool ShowDetailProperties => HasSelectedCard && (!HasDetailChat || _showDetailProperties);

    /// <summary>View model backing the side-rail EmbeddedTerminalPane when clicking a card with a live session.</summary>
    public TerminalViewViewModel DetailTerminal { get; } = new(TimeProvider.System, OperatingSystem.IsMacOS());

    /// <summary>Compact inline status bar text for the side-rail live chat pane.</summary>
    public string DetailChatStatusText =>
        !HasDetailChat ? string.Empty
        : DetailTerminal is { HasCard: true, CardBody.Length: > 0 } ? DetailTerminal.CardBody
        : DetailTerminal is { HasBanner: true, EndedText.Length: > 0 } ? DetailTerminal.EndedText
        : DetailTerminal.State switch
        {
            TerminalState.Attached => SelectedCard?.IsRunChipWaiting == true
                ? "Connected — type your answer in the terminal"
                : "Connected — live interactive session",
            TerminalState.Connecting => "Connecting to live agent session…",
            TerminalState.Reconnecting => "Reconnecting agent session…",
            TerminalState.Starting => "Starting agent session…",
            TerminalState.CantReachSindri => "Cannot reach Sindri terminal stream.",
            TerminalState.TakenOver => "Terminal opened in another view.",
            TerminalState.CantAttach => "Live terminal stream unavailable — use Open in Rex to attach.",
            TerminalState.Gone => "Agent session ended or gone.",
            TerminalState.CantTell => "Sindri can't tell yet. Trying again…",
            TerminalState.Ended => "Agent exited; session ended.",
            _ => string.Empty,
        };

    /// <summary>True when the side-rail chat status strip has text to show.</summary>
    public bool HasDetailChatStatus => DetailChatStatusText.Length > 0;

    /// <summary>Switches the side rail to the live agent chat tab.</summary>
    internal void ShowDetailChatTab()
    {
        if (!_showDetailProperties)
        {
            return;
        }

        _showDetailProperties = false;
        Changed(nameof(ShowDetailChat), nameof(ShowDetailProperties));
    }

    /// <summary>Switches the side rail to the card properties and notes tab.</summary>
    internal void ShowDetailPropertiesTab()
    {
        if (_showDetailProperties)
        {
            return;
        }

        _showDetailProperties = true;
        Changed(nameof(ShowDetailChat), nameof(ShowDetailProperties));
    }

    private void SyncDetailChat(BoardCardViewModel? card)
    {
        Changed(nameof(ShowReply), nameof(HasReplyHistory));
        if (card is null || !card.HasLiveChatSession || card.PrimarySessionId is not { Length: > 0 } sessionKey)
        {
            if (_detailChatKey is not null || DetailTerminal.Target is not null)
            {
                _detailChatKey = null;
                StopDetailSession();
                DetailTerminal.Detach();
            }

            Changed(nameof(HasDetailChat), nameof(ShowDetailChat), nameof(ShowDetailProperties), nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
            return;
        }

        var nextKey = $"{card.Id}|{sessionKey}";
        if (string.Equals(_detailChatKey, nextKey, StringComparison.Ordinal))
        {
            Changed(nameof(HasDetailChat), nameof(ShowDetailChat), nameof(ShowDetailProperties), nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
            return;
        }

        _detailChatKey = nextKey;
        StopDetailSession();
        var canStream = CanStreamPeek(card);
        DetailTerminal.Open(BuildPeekTarget(card, canStream), TerminalOpenIntent.Type);
        DrawLastPicture(DetailTerminal, canStream ? sessionKey : null, DrawDetailFrame);
        if (canStream)
        {
            StartDetailSession(card);
        }

        Changed(nameof(HasDetailChat), nameof(ShowDetailChat), nameof(ShowDetailProperties), nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
    }

    private void WireDetailTerminal()
    {
        DetailTerminal.CloseRequested += (_, _) =>
        {
            if (SelectedCard is not null)
            {
                CloseDetail();
            }
        };
        DetailTerminal.SocketRequested += (_, _) =>
        {
            if (SelectedCard is { HasLiveChatSession: true } card)
            {
                StartDetailSession(card);
            }
        };
        DetailTerminal.PropertyChanged += (_, _) => Changed(nameof(DetailChatStatusText), nameof(HasDetailChatStatus), nameof(ShowReply), nameof(HasReplyHistory));
    }

    /// <summary>Sends one typed keystroke into the live side-rail agent chat session.</summary>
    internal Task<TerminalKeyFate> SendDetailKey(string name, string? text) =>
        _detailSession is { } session
            ? session.SendKey(name, text, CancellationToken.None)
            : Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Pastes clipboard text into the live side-rail agent chat session.</summary>
    internal Task<TerminalKeyFate> SendDetailPaste(string text) =>
        TerminalSocketOps.SendPaste(text, _detailSession, DetailTerminal.NoteFate);

    /// <summary>Scrolls the live side-rail agent chat pane by whole screens.</summary>
    internal Task<bool> ScrollDetail(int pages) =>
        _detailSession is { } session
            ? session.ScrollPage(pages, CancellationToken.None)
            : Task.FromResult(false);

    /// <summary>Scrolls the live side-rail agent chat pane by a mouse wheel or trackpad line delta.</summary>
    internal Task<bool> ScrollDetailWheel(int lines, int col, int row) =>
        _detailSession is { } session
            ? session.ScrollWheel(lines, col, row, CancellationToken.None)
            : Task.FromResult(false);

    /// <summary>Resizes the live side-rail agent chat pane to fit the rendered side-rail width and height.</summary>
    internal Task<bool> FitDetailPane(int cols, int rows) =>
        TerminalSocketOps.Fit(cols, rows, ref _detailFit, _detailSession);

    /// <summary>Reports visibility and focus attention for the live side-rail agent chat pane.</summary>
    internal Task<bool> AttendDetailPane(TerminalAttention attention)
    {
        _detailAttention = attention;
        return _detailSession is { } session
            ? session.Attend(attention, CancellationToken.None)
            : Task.FromResult(false);
    }

    private void StartDetailSession(BoardCardViewModel card)
    {
        StopDetailSession();
        if (_connector is null || _url is not { } api || string.IsNullOrWhiteSpace(card.PrimarySessionId))
        {
            return;
        }

        var (provider, sessionId) = SplitSessionRef(card.PrimarySessionId);
#pragma warning disable CA2000 // StopDetailSession cancels and disposes _detailSessionEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _detailSessionEnds = ends;
        var key = card.PrimarySessionId;
        var session = new TerminalSession(_connector, DetailTerminal, grid => DrawLive(key, grid, DrawDetailFrame));
        _detailSession = session;
        SeedDetailSessionState(session);

        var open = new TerminalOpen(api, provider, sessionId, _detailFit?.Cols ?? DetailDefaultCols, _detailFit?.Rows ?? DetailDefaultRows);
        _ = TerminalSocketOps.Pump(session, open, ends.Token, () => ClearDetailSession(session));
    }

    private void SeedDetailSessionState(TerminalSession session)
    {
        if (_detailFit is { } fit)
        {
            _ = session.FitSize(fit.Cols, fit.Rows, CancellationToken.None);
        }

        if (_detailAttention is { } attention)
        {
            _ = session.Attend(attention, CancellationToken.None);
        }
    }

    private void ClearDetailSession(TerminalSession session)
    {
        if (ReferenceEquals(_detailSession, session))
        {
            _detailSession = null;
        }
    }

    private void StopDetailSession()
    {
        _detailSession = null;
        _detailSessionEnds?.Cancel();
        _detailSessionEnds?.Dispose();
        _detailSessionEnds = null;
    }

    private static (string Provider, string SessionId) SplitSessionRef(string raw)
    {
        var slash = raw.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && slash < raw.Length - 1
            ? (raw[..slash], raw[(slash + 1)..])
            : ("claude-code", raw);
    }
}
