using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Live side-rail agent chat inside the right Card Detail Panel (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int DetailDefaultCols = 80;
    private const int DetailDefaultRows = 30;

    private CancellationTokenSource? _detailSessionEnds;
    private string? _detailChatKey;
    private bool _showDetailProperties;

    /// <summary>Draws a live terminal frame into the side-rail Card Detail chat pane when wired by the view.</summary>
    internal Action<TerminalGrid>? DrawDetailFrame { get; set; }

    /// <summary>True when the selected card has a live terminal session to stream in the side rail.</summary>
    public bool HasDetailChat => SelectedCard is { HasLiveChatSession: true };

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
                ? "Connected — type your answer below and press Enter"
                : "Connected — live interactive session",
            TerminalState.Connecting => "Connecting to live agent session…",
            TerminalState.Reconnecting => "Reconnecting agent session…",
            TerminalState.Starting => "Starting agent session…",
            TerminalState.CantReachSindri => "Cannot reach Sindri terminal stream.",
            TerminalState.TakenOver => "Terminal opened in another view.",
            TerminalState.CantAttach => "Live terminal stream unavailable — use Open in Rex to attach.",
            TerminalState.Gone => "Agent session ended or gone.",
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
        if (card is null || !card.HasLiveChatSession || card.PrimarySessionId is not { Length: > 0 } sessionKey)
        {
            if (_detailChatKey is not null || DetailTerminal.Target is not null)
            {
                _detailChatKey = null;
                StopDetailSession();
                DetailTerminal.Close();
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
        DetailTerminal.PropertyChanged += (_, _) => Changed(nameof(DetailChatStatusText), nameof(HasDetailChatStatus));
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
        var session = new TerminalSession(_connector, DetailTerminal, grid => DrawDetailFrame?.Invoke(grid));
        _ = PumpPeekSession(session, new TerminalOpen(api, provider, sessionId, DetailDefaultCols, DetailDefaultRows), ends.Token);
    }

    private void StopDetailSession()
    {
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
