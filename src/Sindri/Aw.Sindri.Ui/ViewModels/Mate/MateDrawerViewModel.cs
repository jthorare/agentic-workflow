using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>
/// The Centralized Mate's drawer (Boards PR 8): a layer over the page, opened by Cmd+Shift+M (Ctrl+Shift+M elsewhere), that holds one live terminal on the Mate's session (<c lang="text">claude-code/snd-mate</c>).
/// Opening reads GET /sindri/mate; when the session runs, the terminal attaches, and when it doesn't, the drawer offers Start (POST /sindri/mate/restart). Closing cancels the read and the stream, never the Mate:
/// its session stays up for the next open.
/// </summary>
internal sealed class MateDrawerViewModel : ObservableObject
{
    internal const string Provider = "claude-code";
    internal const string SessionId = "snd-mate";
    private const int DefaultCols = 100;
    private const int DefaultRows = 36;

    private readonly ISindriApi _api;
    private readonly Func<Uri?> _apiUrl;
    private readonly ITerminalConnector? _connector;
    private CancellationTokenSource? _reads;
    private CancellationTokenSource? _stream;

    /// <summary>The drawer over its ports.</summary>
    /// <param name="api">The API.</param>
    /// <param name="apiUrl">The control plane's address, or null while it is not known.</param>
    /// <param name="connector">Opens the terminal stream; none shows the status only.</param>
    internal MateDrawerViewModel(ISindriApi api, Func<Uri?> apiUrl, ITerminalConnector? connector)
    {
        (_api, _apiUrl, _connector) = (api, apiUrl, connector);
        Terminal = new TerminalViewViewModel(TimeProvider.System, OperatingSystem.IsMacOS());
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

    /// <summary>The Start button's label: Start before the first run, Restart once it runs.</summary>
    public string StartLabel => IsRunning ? "Restart" : "Start the Mate";

    /// <summary>Opens the drawer and reads the Mate's state.</summary>
    internal void Open()
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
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
        if (_apiUrl() is not { } url || IsBusy)
        {
            return;
        }

        var token = Fresh(ref _reads);
        (IsBusy, StatusText) = (true, "Starting the Mate…");
        try
        {
            Show(await _api.RestartMate(url, token).ConfigureAwait(true), url);
        }
        catch (OperationCanceledException)
        {
            // closed while starting: the Mate still starts, and the next open reads it
        }
        finally
        {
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
            (IsRunning, StatusText) = (false, answer.Error.Message + " (" + answer.Error.Code + ")");
        }
        else if (!answer.Value.IsRunning)
        {
            (IsRunning, StatusText) = (false, "The Mate is not running. Start it to ask about your boards, PRs and queue.");
            StopStream();
        }
        else
        {
            (IsRunning, StatusText) = (true, string.Empty);
            Attach(url);
        }

        OnChanged(nameof(ShowStatus));
        OnChanged(nameof(StartLabel));
    }

    private void Attach(Uri url)
    {
        StopStream();
        if (_connector is null)
        {
            return;
        }

        Terminal.Open(new TerminalTarget { Key = Provider + "/" + SessionId, Name = Title, Kind = TerminalKind.Listed, SocketKind = "tmux", CanAttach = true }, TerminalOpenIntent.Type);
        var ends = Fresh(ref _stream);
        var session = new TerminalSession(_connector, Terminal, grid => DrawFrame?.Invoke(grid));
        _ = Pump(session, new TerminalOpen(url, Provider, SessionId, DefaultCols, DefaultRows), ends);
    }

    private static async Task Pump(TerminalSession session, TerminalOpen open, CancellationToken token)
    {
        try
        {
            await session.Run(open, token).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Net.WebSockets.WebSocketException or HttpRequestException or OperationCanceledException)
        {
            // socket errors show as the terminal's own state
        }
    }

    private void StopStream() => Cancel(ref _stream);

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
