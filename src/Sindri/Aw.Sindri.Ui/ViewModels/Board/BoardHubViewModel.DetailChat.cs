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

    /// <summary>True when the selected card's side rail has a Terminal tab: every stored card, and any card with a live session.</summary>
    public bool HasDetailChat => SelectedCard is { } card && (IsStoredCard || card.HasLiveChatSession);

    // a terminal that takes typing: not one whose agent exited, whose session is gone or that can't be attached (issue 5956)
    private bool HasLiveTerminal => DetailTerminal.Target is not null && DetailTerminal.State is not (TerminalState.Ended or TerminalState.Gone or TerminalState.CantAttach);

    /// <summary>True while the side rail displays the selected card's live interactive agent chat.</summary>
    public bool ShowDetailChat => HasDetailChat && !_showDetailProperties;

    /// <summary>True while the side rail displays the selected card's metadata and notes form.</summary>
    public bool ShowDetailProperties => HasSelectedCard && (!HasDetailChat || _showDetailProperties);

    /// <summary>View model backing the side-rail EmbeddedTerminalPane when clicking a card with a live session.</summary>
    public TerminalViewViewModel DetailTerminal { get; } = new(TimeProvider.System, OperatingSystem.IsMacOS());

    /// <summary>Compact inline status bar text for the side-rail live chat pane.</summary>
    public string DetailChatStatusText =>
        !HasDetailChat || DetailTerminal.Target is null ? string.Empty
        : Awaits && DetailTerminal.State != TerminalState.Attached ? Labels.BoardStartingAgent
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
    public bool HasDetailChatStatus => !ShowRailBar && DetailChatStatusText.Length > 0;

    /// <summary>Switches the side rail to the live agent chat tab.</summary>
    internal void ShowDetailChatTab()
    {
        if (!_showDetailProperties)
        {
            return;
        }

        _showDetailProperties = false;
        Changed(nameof(ShowDetailChat), nameof(ShowDetailProperties));
        RailChanged();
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
        RailChanged();
    }

    private void SyncDetailChat(BoardCardViewModel? card)
    {
        Changed(nameof(ShowReply), nameof(HasReplyHistory));
        if (card is not null)
        {
            SyncRailTerminal(card);
        }
        else
        {
            DetachDetail();
        }

        DetailChatChanged();
    }

    // a live session streams; an ended one keeps its screen and no socket
    private void SyncRailTerminal(BoardCardViewModel card)
    {
        var live = SessionOf(card);
        var key = live ?? (IsStoredCard ? _railSessions.GetValueOrDefault(card.Id) : null);
        if (key is null)
        {
            DetachDetail();
            return;
        }

        var nextKey = $"{card.Id}|{key}";
        if (!string.Equals(_detailChatKey, nextKey, StringComparison.Ordinal))
        {
            OpenRailTerminal(card, nextKey, key, live is not null);
        }
        else if (live is null && DetailTerminal.State is not (TerminalState.Attached or TerminalState.Ended))
        {
            EndRailTerminal();   // an attached socket says for itself when the agent is gone
        }
    }

    private void OpenRailTerminal(BoardCardViewModel card, string chatKey, string session, bool live)
    {
        _detailChatKey = chatKey;
        _railSessions[card.Id] = session;
        StopDetailSession();
        var canStream = _connector is not null && _url is not null;
        DetailTerminal.Open(BuildRailTarget(card, session, canStream), live ? TerminalOpenIntent.Type : TerminalOpenIntent.Look);
        DrawLastPicture(DetailTerminal, canStream ? session : null, DrawDetailFrame);
        if (!live)
        {
            DetailTerminal.SessionEnded();
        }
        else if (canStream)
        {
            StartDetailSession(session);
        }
    }

    private void EndRailTerminal()
    {
        StopDetailSession();
        DetailTerminal.SessionEnded();
    }

    private void DetachDetail()
    {
        if (_detailChatKey is null && DetailTerminal.Target is null)
        {
            return;
        }

        _detailChatKey = null;
        StopDetailSession();
        DetailTerminal.Detach();
    }

    private void DetailChatChanged()
    {
        Changed(nameof(HasDetailChat), nameof(ShowDetailChat), nameof(ShowDetailProperties), nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
        RailChanged();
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
            if (Awaits)
            {
                NoteDialledAgain();
                _ = LoadReplies(CancellationToken.None);   // the seat may say by now that the agent ended
            }

            if (SelectedCard is { } card && SessionOf(card) is { } session)
            {
                StartDetailSession(session);
            }
        };
        DetailTerminal.PropertyChanged += (_, _) => OnDetailTerminalChanged();
    }

    private void OnDetailTerminalChanged()
    {
        if (!KeepsWaiting() && DetailTerminal.State == TerminalState.Gone)
        {
            EndRailTerminal();   // a session that is gone has ended: its screen stays, with Resume
            return;
        }

        Changed(nameof(DetailChatStatusText), nameof(HasDetailChatStatus), nameof(ShowReply), nameof(HasReplyHistory));
        RailChanged();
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

    private void StartDetailSession(string key)
    {
        StopDetailSession();
        if (_connector is null || _url is not { } api)
        {
            return;
        }

        var (provider, sessionId) = SplitSessionRef(key);
#pragma warning disable CA2000 // StopDetailSession cancels and disposes _detailSessionEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _detailSessionEnds = ends;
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
