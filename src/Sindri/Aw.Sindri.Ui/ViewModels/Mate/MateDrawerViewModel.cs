using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>
/// The Centralized Mate's drawer (Boards PR 8): a layer over the page, opened by Cmd+Shift+M (Ctrl+Shift+M elsewhere), that holds one live terminal on the Mate's session (<c lang="text">claude-code/snd-mate</c>).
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
    public bool IsBusy { get; private set => Set(ref field, value); }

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

        if (IsBusy)
        {
            return;
        }

        Cancel(ref _reads);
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
            (IsRunning, StatusText) = (false, "Sindri is not running.");
            return;
        }

        if (_starts is not null)
        {
            return;   // a start in flight shows its own answer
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
            (IsRunning, StatusText, Note) = (false, answer.Error.Message + " (" + answer.Error.Code + ")", string.Empty);
        }
        else if (!answer.Value.IsRunning)
        {
            _stale = answer.Value.IsStale;
            _rexBlock = null;
            (IsRunning, Note, StatusText) = (false, string.Empty, _stale
                ? "The Mate's session is left from before Sindri restarted and can't reach its tools yet. Sindri brings it back by itself; Restart does it now."
                : "The Mate is not running. Start it to orchestrate boards, PRs, workflows and agents.");
            StopStream();
        }
        else
        {
            _stale = false;
            _rexBlock = answer.Value.RexBlock;
            (IsRunning, StatusText, Note) = (true, string.Empty, answer.Value.Note ?? string.Empty);
            Attach(url);
        }

        OnChanged(nameof(ShowStatus));
        OnChanged(nameof(StartLabel));
        OnChanged(nameof(CanOpenInRex));
    }

    private void Attach(Uri url)
    {
        StopStream();
        if (_connector is null)
        {
            return;
        }

        Terminal.Open(new TerminalTarget { Key = Provider + "/" + SessionId, Name = Title, Kind = TerminalKind.Listed, SocketKind = string.IsNullOrWhiteSpace(_rexBlock) ? "tmux" : "rex", CanAttach = true }, TerminalOpenIntent.Type);
        StartStream(url, _connector);
    }

    // why: a retry takes a new socket and leaves the terminal as it is, so what it counts across retries goes on (#6394)
    private void Reconnect()
    {
        if (IsOpen && IsRunning && _connector is not null && _apiUrl() is { } url)
        {
            StopStream();
            StartStream(url, _connector);
        }
    }

    private void StartStream(Uri url, ITerminalConnector connector)
    {
        var ends = Fresh(ref _stream);
        var session = new TerminalSession(connector, Terminal, grid => DrawFrame?.Invoke(grid));
        _session = session;
        var (cols, rows) = _fit ?? (DefaultCols, DefaultRows);
        _ = TerminalSocketOps.Pump(session, new TerminalOpen(url, Provider, SessionId, cols, rows), ends);
    }

    /// <summary>A key typed in the terminal goes to the Mate's session.</summary>
    /// <param name="name">The route name.</param>
    /// <param name="text">The characters it typed, or null.</param>
    /// <returns>What became of the key.</returns>
    internal Task<TerminalKeyFate> SendKey(string name, string? text) =>
        _session?.SendKey(name, text, CancellationToken.None) ?? Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Text pasted into the terminal goes to the Mate's session as one paste.</summary>
    /// <param name="text">The clipboard's text.</param>
    /// <returns>What became of the paste.</returns>
    internal Task<TerminalKeyFate> SendPaste(string text) => TerminalSocketOps.SendPaste(text, _session, Terminal.NoteFate);

    /// <summary>The pane fits a new size: the session gets it, and the next attach opens at it.</summary>
    /// <param name="cols">The columns.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>When the size was sent.</returns>
    internal Task Fit(int cols, int rows) => TerminalSocketOps.Fit(cols, rows, ref _fit, _session);

    /// <summary>Scrolls the Mate terminal by whole screens.</summary>
    /// <param name="pages">Screens to move: positive back, negative towards live.</param>
    /// <returns>True when a scroll or key message went out.</returns>
    internal Task<bool> ScrollPage(int pages) => _session?.ScrollPage(pages, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>Scrolls the Mate terminal by a mouse wheel or trackpad line delta.</summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based column under the pointer, or 0 when unknown.</param>
    /// <param name="row">1-based row under the pointer, or 0 when unknown.</param>
    /// <returns>True when a scroll or wheel message went out.</returns>
    internal Task<bool> ScrollWheel(int lines, int col, int row) => _session?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    private void StopStream()
    {
        _session = null;
        Cancel(ref _stream);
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
