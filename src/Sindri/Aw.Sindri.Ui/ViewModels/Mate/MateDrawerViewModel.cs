using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>
/// The Centralized Mate's drawer (Boards PR 8): a panel beside the page, opened by Cmd+Shift+M (Ctrl+Shift+M elsewhere), that holds one live terminal on the Mate's session (<c lang="text">claude-code/snd-mate</c>).
/// Opening reads GET /sindri/mate; when the session runs, the terminal attaches, and when it doesn't, the drawer offers Start (POST /sindri/mate/restart). Closing cancels the read and the stream, never the Mate:
/// its session stays up for the next open, and a start in flight finishes (it has its own limit; closing the drawer must not leave the Mate half replaced).
/// Keys, pastes and the fitted size go to the session's socket through <see cref="SendKey"/>, <see cref="SendPaste"/> and <see cref="Fit"/>.
/// </summary>
internal sealed partial class MateDrawerViewModel : ObservableObject
{
    internal const string Provider = "claude-code";
    internal const string SessionId = "snd-mate";
    private const int DefaultCols = 100;
    private const int DefaultRows = 36;

    private readonly ISindriApi _api;
    private readonly Func<Uri?> _apiUrl;
    private readonly ITerminalConnector? _connector;
    private static readonly TimeSpan _startLimit = TimeSpan.FromMinutes(2);

    private CancellationTokenSource? _reads;
    private CancellationTokenSource? _starts;
    private CancellationTokenSource? _stream;
    private TerminalSession? _session;
    private (int Cols, int Rows)? _fit;
    private bool _stale;
    private string? _rexBlock;

    /// <summary>The drawer over its ports.</summary>
    /// <param name="api">The API.</param>
    /// <param name="apiUrl">The control plane's address, or null while it is not known.</param>
    /// <param name="connector">Opens the terminal stream; none shows the status only.</param>
    internal MateDrawerViewModel(ISindriApi api, Func<Uri?> apiUrl, ITerminalConnector? connector)
    {
        (_api, _apiUrl, _connector) = (api, apiUrl, connector);
        Terminal = new TerminalViewViewModel(TimeProvider.System, OperatingSystem.IsMacOS()) { Acts = new TerminalCardActs(TerminalCardActs.Rex(api, apiUrl)) };
        Terminal.SocketRequested += (_, _) => Reconnect();
    }

    /// <summary>Draws a live terminal frame into the pane, wired by the view.</summary>
    internal Action<TerminalGrid>? DrawFrame { get; set; }

    /// <summary>The drawer's title and accessible name.</summary>
    public string Title { get; } = "Centralized Mate";

    /// <summary>The key that opens and closes it, for the hint.</summary>
    public string KeyHint { get; } = OperatingSystem.IsMacOS() ? "⌘⇧M" : "Ctrl+Shift+M";

    /// <summary>The live terminal on the Mate's session.</summary>
    public TerminalViewViewModel Terminal { get; }

    /// <summary>True while the drawer shows.</summary>
    public bool IsOpen { get; private set => Set(ref field, value); }

    /// <summary>True while a read or a start is in flight.</summary>
    public bool IsBusy
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(CanRestart));
        }
    }

    /// <summary>True when the Mate's session runs and the terminal shows.</summary>
    public bool IsRunning { get; private set => Set(ref field, value); }

    /// <summary>True when the drawer shows the status card with Start instead of the terminal.</summary>
    public bool ShowStatus => !IsRunning;

    /// <summary>The status line: what the Mate's state is or why it can't be reached.</summary>
    public string StatusText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why the running Mate began a new conversation instead of resuming its last one; empty when it resumed.</summary>
    public string Note { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The Start button's label: Start before the first run, Restart once it runs.</summary>
    public string StartLabel => IsRunning || _stale ? "Restart" : "Start the Mate";

    /// <summary>True when the running Mate is hosted natively in Rex and can be focused in Rex.app.</summary>
    public bool CanOpenInRex => IsRunning && !string.IsNullOrWhiteSpace(_rexBlock);

    /// <summary>Why the last Open in Rex failed; empty otherwise.</summary>
    public string RexNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Opens the drawer and reads the Mate's state.</summary>
    internal void Open()
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
        RexNote = string.Empty;
        SwitchError = string.Empty;
        _ = Refresh();
    }

    /// <summary>Closes the drawer: the read and the stream stop, the Mate keeps running.</summary>
    internal void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Cancel(ref _reads);
        SyncAgent(status: null);
        StopStream();
    }

    /// <summary>Opens the drawer when it is closed and closes it when it is open (Cmd+Shift+M).</summary>
    internal void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Starts the Mate, or replaces the one that runs, and attaches the terminal.</summary>
    /// <returns>When the start finished.</returns>
    internal async Task Start()
    {
        if (_apiUrl() is not { } url)
        {
            StatusText = "Sindri is not running. Start Sindri first.";
            return;
        }

        if (IsBusy || _switches is not null)
        {
            return;
        }

        Cancel(ref _reads);
        SwitchError = string.Empty;
        LockAgentForStart();
        var token = Fresh(ref _starts);
        _starts?.CancelAfter(_startLimit);
        (IsBusy, StatusText) = (true, "Starting the Mate…");
        try
        {
            Show(await _api.RestartMate(url, token).ConfigureAwait(true), url);
        }
        catch (OperationCanceledException)
        {
            StatusText = "The Mate did not start in time. Try again.";
        }
        finally
        {
            Cancel(ref _starts);
            IsBusy = false;
        }
    }

    /// <summary>Reads the Mate's state and attaches the terminal when it runs.</summary>
    /// <returns>When the read finished.</returns>
    internal async Task Refresh()
    {
        if (_apiUrl() is not { } url)
        {
            SyncAgent(status: null);
            (IsRunning, StatusText) = (false, "Sindri is not running.");
            return;
        }

        if (_starts is not null || _switches is not null)
        {
            return;   // a start or switch in flight shows its own answer
        }

        var token = Fresh(ref _reads);
        (IsBusy, StatusText) = (true, "Reading the Mate…");
        try
        {
            Show(await _api.GetMate(url, token).ConfigureAwait(true), url);
        }
        catch (OperationCanceledException)
        {
            // closed while reading
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Steps the terminal's clock; the view's timer calls it.</summary>
    internal void Tick() => Terminal.Tick();

    private void Show(Result<MateStatusView> answer, Uri url)
    {
        if (!IsOpen)
        {
            return;
        }

        if (answer.IsError)
        {
            _rexBlock = null;
            SyncAgent(status: null);
            (IsRunning, StatusText, Note) = (false, answer.Error.Message + " (" + answer.Error.Code + ")", string.Empty);
        }
        else if (!answer.Value.IsRunning)
        {
            _stale = answer.Value.IsStale;
            _rexBlock = null;
            SyncAgent(status: null);
            (IsRunning, Note, StatusText) = (false, string.Empty, _stale
                ? "The Mate's session is left from before Sindri restarted and can't reach its tools yet. Sindri brings it back by itself; Restart does it now."
                : "The Mate is not running. Start it to orchestrate boards, PRs, workflows and agents.");
            StopStream();
        }
        else
        {
            _stale = false;
            _rexBlock = answer.Value.RexBlock;
            SyncAgent(answer.Value);
            (IsRunning, StatusText, Note) = (true, string.Empty, answer.Value.Note ?? string.Empty);
            Attach(url);
        }

        OnChanged(nameof(ShowStatus));
        OnChanged(nameof(StartLabel));
        OnChanged(nameof(CanOpenInRex));
    }

    // A fresh source replaces the one a read or the stream held; the old one is cancelled and disposed, so a late answer never lands (never CancellationToken.None).
    private static CancellationToken Fresh(ref CancellationTokenSource? slot)
    {
        Cancel(ref slot);
        slot = new CancellationTokenSource();
        return slot.Token;
    }

    private static void Cancel(ref CancellationTokenSource? slot)
    {
        slot?.Cancel();
        slot?.Dispose();
        slot = null;
    }
}
