using System.Runtime.CompilerServices;
using System.Text.Json;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The in-memory terminal connector: replays the "out" lines of A8's fixture (tests/fixtures/terminal-ws/claude-session.jsonl) or a script, records what was sent, and can refuse or close with a code.</summary>
internal sealed class FakeTerminalConnector : ITerminalConnector, ITerminalAttachments
{
    private readonly List<(string Session, string Name, byte[] Bytes)> _kept = [];
    private readonly List<string> _sent = [];
    private readonly List<string> _connected = [];
    private readonly List<TerminalOpen> _opens = [];
    private int _live;

    /// <summary>Every file kept, in order.</summary>
    public IReadOnlyList<(string Session, string Name, byte[] Bytes)> Kept => _kept;

    /// <summary>The path a kept file answers.</summary>
    public string StoredPath { get; set; } = "/home/x/.sindri/attachments/crd_1/att_1.png";

    /// <summary>When set, Keep answers that the path is not to be typed.</summary>
    public bool Held { get; set; }

    /// <summary>When set, Keep refuses with these words.</summary>
    public string? Refusal { get; set; }

    /// <summary>The server messages to play, in order; defaults to the fixture's.</summary>
    public IReadOnlyList<string>? Script { get; set; }

    /// <summary>The close code the link ends with after the script; null for 1001.</summary>
    public int? EndsWith { get; set; }

    /// <summary>When true, the link throws a WebSocketException after the script (a socket that died without a close frame).</summary>
    public bool ThrowsAfterScript { get; set; }

    /// <summary>When true, the link keeps yielding after its token is cancelled (a frame already read when the view switched).</summary>
    public bool IgnoresCancellation { get; set; }

    /// <summary>When true, the link stays open after the script until its token is cancelled (a live pane a window test types into).</summary>
    public bool StaysOpen { get; set; }

    /// <summary>When true, Connect answers null (the socket could not open).</summary>
    public bool Refuse { get; set; }

    /// <summary>Every client message sent through any link, in order, as of now. The session answers pings off the UI thread, so the list is read and written under a lock.</summary>
    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    /// <summary>Runs once the reader has taken a message and asks for the next: a test holds the script here until a frame is drawn, or learns that all of it was read.</summary>
    public Func<TerminalServerMessage, Task>? AfterMessage { get; set; }

    /// <summary>Runs before each client message is recorded, so a test can act while a send is in flight (a fit landing mid-send).</summary>
    public Func<string, Task>? BeforeSend { get; set; }

    /// <summary>Holds the script after each frame until the test says that frame was drawn, so a test that looks at every frame gets every frame.</summary>
    /// <returns>Call it once for each drawn frame.</returns>
    public Action WaitForEachDraw()
    {
        var drawn = new SemaphoreSlim(0);
        AfterMessage = message => message.Kind == TerminalServerKind.Frame ? drawn.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken) : Task.CompletedTask;
        return () => drawn.Release();
    }

    /// <summary>Every open request a connect carried, in order (the size a hello opens with).</summary>
    public IReadOnlyList<TerminalOpen> Opens => _opens;

    /// <summary>The links that were opened and are not yet disposed.</summary>
    public int Live => Volatile.Read(ref _live);

    /// <summary>Every session connected, provider/id.</summary>
    public IReadOnlyList<string> Connected => _connected;

    /// <summary>The "out" messages of the fixture, as JSON text.</summary>
    public static IReadOnlyList<string> FixtureOut()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "terminal-ws", "claude-session.jsonl");
        var lines = new List<string>();
        foreach (var line in File.ReadLines(path))
        {
            using var doc = JsonDocument.Parse(line);
            if (string.Equals(doc.RootElement.GetProperty("dir").GetString(), "out", StringComparison.Ordinal))
            {
                lines.Add(doc.RootElement.GetProperty("msg").GetRawText());
            }
        }

        return lines;
    }

    public Task<TerminalAttached> Keep(Uri api, string session, string name, byte[] bytes, CancellationToken cancellationToken)
    {
        if (Refusal is null)
        {
            _kept.Add((session, name, bytes));
        }

        return Task.FromResult(Refusal is { } why ? new TerminalAttached(Path: null, why) : new TerminalAttached(StoredPath, Refusal: null, Held));
    }

    public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
    {
        if (Refuse)
        {
            return Task.FromResult<ITerminalLink?>(null);
        }

        _connected.Add(open.Provider + "/" + open.Id);
        _opens.Add(open);
        _ = Interlocked.Increment(ref _live);
        return Task.FromResult<ITerminalLink?>(new Link(this));
    }

    // Plays what the owner held when it connected: a session reads on the pool, so a script set for the next socket must not reach this one.
    private sealed class Link(FakeTerminalConnector owner) : ITerminalLink
    {
        private readonly IReadOnlyList<string> _script = owner.Script ?? FixtureOut();
        private readonly (bool StaysOpen, bool Throws, int? EndsWith) _end = (owner.StaysOpen, owner.ThrowsAfterScript, owner.EndsWith);

        public int? CloseCode { get; private set; }

        public async IAsyncEnumerable<TerminalServerMessage> Read([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var json in _script)
            {
                if (!owner.IgnoresCancellation)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var message = TerminalSocketMessages.Parse(json);
                yield return message;
                await (owner.AfterMessage?.Invoke(message) ?? Task.CompletedTask);
                await Task.Yield();
            }

            if (_end.StaysOpen)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(true);
            }

            if (_end.Throws)
            {
                throw new System.Net.WebSockets.WebSocketException("The remote party closed the WebSocket connection without completing the close handshake.");
            }

            CloseCode = _end.EndsWith ?? 1001;
        }

        public async Task<bool> Send(string json, CancellationToken cancellationToken)
        {
            if (owner.BeforeSend is { } before)
            {
                await before(json).ConfigureAwait(true);
            }

            lock (owner._sent)
            {
                owner._sent.Add(json);
            }

            return true;
        }

        public ValueTask DisposeAsync()
        {
            _ = Interlocked.Decrement(ref owner._live);
            return ValueTask.CompletedTask;
        }
    }
}
