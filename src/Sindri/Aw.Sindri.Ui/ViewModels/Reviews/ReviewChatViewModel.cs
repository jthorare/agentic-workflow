using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Api.Setup;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The right-hand review chat of the PR page (#5525 R3): a width the viewer drags and Sindri remembers, one agent session per PR started through Sindri's own start route (a one-off in the repo's
/// checkout), the terminal of that session, and an input that sends to it. Cmd+click citations land in the input. The session stays after the page closes, so the PR reattaches to it.
/// </summary>
internal sealed partial class ReviewChatViewModel : ObservableObject, IDisposable
{
    private const int DefaultCols = 80;
    private const int DefaultRows = 30;

    private readonly ISindriApi _api;
    private readonly Preferences? _preferences;
    private readonly ITerminalConnector? _connector;
    private readonly Func<string> _newActId;
    private readonly Dictionary<string, (string Provider, string Id)> _sessions = new(StringComparer.Ordinal);
    private Uri? _url;
    private string _repo = string.Empty;
    private int _number;
    private string _pullUrl = string.Empty;
    private string _title = string.Empty;
    private CancellationTokenSource? _socketEnds;
    private TerminalSession? _socket;

    internal ReviewChatViewModel(ISindriApi api, Preferences? preferences, ITerminalConnector? connector, Func<string> newActId, TimeProvider? clock = null)
    {
        (_api, _preferences, _connector, _newActId) = (api, preferences, connector, newActId);
        Terminal = new TerminalViewViewModel(clock ?? TimeProvider.System, OperatingSystem.IsMacOS()) { Acts = new TerminalCardActs(TerminalCardActs.Rex(api, () => _url)) };
        Terminal.SocketRequested += (_, _) => Reconnect();
        Terminal.PropertyChanged += (_, _) => OnChanged(nameof(TerminalStatusText));
    }

    /// <summary>Draws a live terminal frame into the pane when the view wired it.</summary>
    internal Action<TerminalGrid>? DrawFrame { get; set; }

    /// <summary>The terminal view model of the attached session.</summary>
    public TerminalViewViewModel Terminal { get; }

    /// <summary>Where the chat stands.</summary>
    public ReviewChatState State
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsStart));
            OnChanged(nameof(ShowsTerminal));
            OnChanged(nameof(CanSend));
        }
    }

    /// <summary>True when the pane offers Start (no agent yet, or the start failed).</summary>
    public bool ShowsStart => State is ReviewChatState.Idle or ReviewChatState.Failed;

    /// <summary>True when the terminal shows (starting or live).</summary>
    public bool ShowsTerminal => State is ReviewChatState.Starting or ReviewChatState.Live;

    /// <summary>The line under the heading: starting, the failure, or the terminal's own status.</summary>
    public string StatusText { get; private set => Set(ref field, value); } = Labels.ReviewChatIdle;

    /// <summary>The terminal's connection words ("Connected", "Reconnecting…"), empty when live and quiet.</summary>
    public string TerminalStatusText => State == ReviewChatState.Live ? Terminal.StateWord : string.Empty;

    /// <summary>What the reviewer typed, with the citations Cmd+click added.</summary>
    public string Draft
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanSend));
        }
    } = string.Empty;

    /// <summary>True when Send can be pressed: a live session and some text.</summary>
    public bool CanSend => !IsHeld && State == ReviewChatState.Live && !string.IsNullOrWhiteSpace(Draft);

    private bool MayStart => !IsHeld && State != ReviewChatState.Starting;

    /// <summary>True while the page shows no current head: Start and Send do nothing.</summary>
    public bool IsHeld
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSend));
        }
    }

    /// <summary>Raised when a citation was added, so the view can move the caret to the end of the input.</summary>
    internal event EventHandler? DraftCited;

    /// <summary>Cmd+click on a PR, file, diff line, comment or check: its citation goes to the end of the input.</summary>
    /// <param name="citation">The citation (<see cref="ReviewCitations"/>).</param>
    internal void Cite(string citation)
    {
        Draft = ReviewCitations.Append(Draft, citation);
        DraftCited?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The page shows a PR: the chat is for that PR. Another PR's session stays running; this PR's own is attached again when it has one.</summary>
    /// <param name="api">The API's base URL.</param>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="url">The PR's address.</param>
    /// <param name="title">The PR's title.</param>
    internal void Bind(Uri api, string repo, int number, string url, string title)
    {
        var same = string.Equals(_repo, repo, StringComparison.Ordinal) && _number == number;
        (_url, _repo, _number, _pullUrl, _title) = (api, repo, number, url, title);
        if (same && State != ReviewChatState.Idle)
        {
            return;
        }

        StopSocket();
        Terminal.Detach();
        if (!same)
        {
            Draft = string.Empty;
        }

        if (_sessions.ContainsKey(Key))
        {
            State = ReviewChatState.Live;
            Attach();
        }
        else
        {
            (State, StatusText) = (ReviewChatState.Idle, Labels.ReviewChatIdle);
        }
    }

    /// <summary>Start review chat: starts a one-off agent in the PR's repo and attaches to it.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>When the agent is attached or the start failed.</returns>
    internal async Task Start(CancellationToken cancellationToken)
    {
        if (_url is not { } api || !MayStart)
        {
            return;
        }

        (State, StatusText) = (ReviewChatState.Starting, Labels.ReviewChatStarting);
        // why: the page can move to another PR while the calls run; the session belongs to the PR the press was on
        var (key, repo, number, pullUrl, title) = (Key, _repo, _number, _pullUrl, _title);
        var setup = await _api.Setup(api, cancellationToken).ConfigureAwait(true);
        if (setup.IsError)
        {
            Fail(setup.Error.Message, key);
            return;
        }

        var known = ProfileRepo(setup.Value, repo[(repo.IndexOf('/', StringComparison.Ordinal) + 1)..]);
        if (known is null)
        {
            Fail(Labels.ReviewChatNoRepo(repo), key);
            return;
        }

        var last = await _api.LastStart(api, cancellationToken).ConfigureAwait(true);
        var agent = last.IsSuccess && !string.IsNullOrEmpty(last.Value.Agent) ? last.Value.Agent : "claude-code";
        var request = new StartAgentRequest(known, agent, Labels.ReviewChatPrompt(repo, number, pullUrl, title), Worktree: false, _newActId());
        var started = await _api.Start(api, request, cancellationToken).ConfigureAwait(true);
        if (started.IsError)
        {
            Fail(started.Error.Message, key);
            return;
        }

        _sessions[key] = (agent, started.Value.Id);
        if (string.Equals(Key, key, StringComparison.Ordinal))
        {
            (State, StatusText) = (ReviewChatState.Live, string.Empty);
            Attach();
        }
    }

    /// <summary>Send: the text goes to the agent as one paste, then Enter. The box empties when it went; a refusal leaves the text and says so.</summary>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>When the text went or was refused.</returns>
    internal async Task Send(CancellationToken cancellationToken)
    {
        if (!CanSend || _socket is not { } socket)
        {
            return;
        }

        var text = Draft.Trim();
        var fate = await socket.SendPaste(text, cancellationToken).ConfigureAwait(true);
        if (fate is TerminalKeyFate.Sent or TerminalKeyFate.Queued)
        {
            _ = await socket.SendKey("Enter", text: null, cancellationToken).ConfigureAwait(true);
            (Draft, StatusText) = (string.Empty, string.Empty);
        }
        else
        {
            StatusText = fate == TerminalKeyFate.TooBig ? Labels.ReviewChatTooBig : Labels.ReviewChatNotSent;
        }
    }

    /// <summary>Opens the terminal of this PR's session and starts its socket.</summary>
    internal void Attach()
    {
        if (_url is not { } api || _connector is null || !_sessions.TryGetValue(Key, out var session))
        {
            return;
        }

        Terminal.Open(new TerminalTarget { Key = Key, Name = _repo + "#" + _number.ToString(System.Globalization.CultureInfo.InvariantCulture), Kind = TerminalKind.Listed, SocketKind = "tmux", JumpSession = session.Provider + "/" + session.Id }, TerminalOpenIntent.Look);
        StartSocket(api, session);
    }

    // why: opening the terminal again would start over what it counts across retries (the minute of "Can't tell yet", #6394), so a retry only takes a new socket
    private void Reconnect()
    {
        if (_url is { } api && _connector is not null && _sessions.TryGetValue(Key, out var session) && string.Equals(Terminal.Target?.Key, Key, StringComparison.Ordinal))
        {
            StartSocket(api, session);
            return;
        }

        Attach();
    }

    private void StartSocket(Uri api, (string Provider, string Id) session)
    {
        if (_connector is null)
        {
            return;
        }

        StopSocket();
#pragma warning disable CA2000 // StopSocket cancels and disposes _socketEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _socketEnds = ends;
        var socket = new TerminalSession(_connector, Terminal, grid => DrawFrame?.Invoke(grid));
        _socket = socket;
        _ = TerminalSocketOps.Pump(socket, new TerminalOpen(api, session.Provider, session.Id, DefaultCols, DefaultRows), ends.Token);
    }

    /// <summary>The pane fitted a new size: it goes to the socket.</summary>
    /// <param name="cols">Columns.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>When it was sent.</returns>
    internal Task Fit(int cols, int rows) => _socket?.FitSize(cols, rows, CancellationToken.None) ?? Task.CompletedTask;

    /// <summary>The pane got or lost the keys, showed or hid: Serve captures at the matching rate.</summary>
    /// <param name="attention">The new attention.</param>
    /// <returns>When it was sent.</returns>
    internal Task Attend(TerminalAttention attention) => _socket?.Attend(attention, CancellationToken.None) ?? Task.CompletedTask;

    /// <summary>Scrolls the review chat terminal by a mouse wheel or trackpad line delta.</summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based column under the pointer, or 0 when unknown.</param>
    /// <param name="row">1-based row under the pointer, or 0 when unknown.</param>
    /// <returns>True when a scroll or wheel message went out.</returns>
    internal Task<bool> ScrollWheel(int lines, int col, int row) => _socket?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    private string Key => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{_repo}#{_number}");

    private static string? ProfileRepo(SetupView setup, string name) =>
        setup.Steps.Where(static s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).SelectMany(static s => s.Items ?? []).Select(static i => i.Repo)
            .FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));

    // A failure shows only while the page is still on the PR whose start failed.
    private void Fail(string detail, string? key = null)
    {
        if (key is null || string.Equals(key, Key, StringComparison.Ordinal))
        {
            (State, StatusText) = (ReviewChatState.Failed, Labels.ReviewChatFailed(detail));
        }
    }

    private void StopSocket()
    {
        _socketEnds?.Cancel();
        _socketEnds?.Dispose();
        (_socketEnds, _socket) = (null, null);
    }

    /// <summary>Stops the socket; the agent session itself keeps running.</summary>
    public void Dispose()
    {
        StopSocket();
        StopAsk();
    }
}
