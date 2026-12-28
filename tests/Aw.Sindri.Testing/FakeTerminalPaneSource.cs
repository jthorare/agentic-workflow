using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Testing;

/// <summary>
/// The pane source that plays a script of frames (agents spec §15.8): the first frame at once, the next one right after each key, text or paste, none
/// on its own. <see cref="FromFixture"/> plays 'tests/fixtures/terminal-ws/claude-session.jsonl', recorded from a real Claude Code session.
/// </summary>
/// <param name="host">The pane the streams report.</param>
/// <param name="script">The frames, in order.</param>
public sealed class FakeTerminalPaneSource(TerminalHost host, IEnumerable<TerminalFrame> script) : ITerminalPaneSource
{
    private readonly List<TerminalFrame> _script = [.. script];
    private readonly List<Stream> _streams = [];

    /// <summary>The pane the streams report.</summary>
    public TerminalHost Host { get; } = host;

    /// <summary>When set, <see cref="Open"/> answers this error (SND-AGENT-015 or 016).</summary>
    public Error? OpenFails { get; set; }

    /// <summary>
    /// When true, typed text (not keys, not paste) is echoed like a tty does: the next frame is the last one with the text added to its first row, instead of the next
    /// scripted frame. Lets the contract check that typed text arrives.
    /// </summary>
    public bool EchoText { get; set; }

    /// <summary>When true, a stream's frame pump throws <see cref="OperationCanceledException"/> after its first frame without any cancel: a slow capture that hit the source's call budget.</summary>
    public bool CaptureTimesOut { get; set; }

    /// <summary>When true, typing text or a key throws <see cref="OperationCanceledException"/> without any cancel: a slow send that hit the source's call budget.</summary>
    public bool SendTimesOut { get; set; }

    /// <summary>When set, typed text is not taken until this ends: a send that waits for a tmux which does not answer. A cancel ends the wait, as it does there.</summary>
    public Task? TextHeld { get; set; }

    /// <summary>Ends when a text send has started to wait for <see cref="TextHeld"/>.</summary>
    public Task TextWaiting => _textWaiting.Task;

    private readonly TaskCompletionSource _textWaiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The rows of history above the live screen, oldest first: what 'scroll' reads (spec §15.8). Empty by default.</summary>
    public IReadOnlyList<string> History { get; set; } = [];

    /// <summary>Adds rows to the end of <see cref="History"/> while a stream is open: new output scrolls the screen up (the anchoring check).</summary>
    /// <param name="rows">How many rows.</param>
    public void AppendHistory(int rows)
    {
        History = [.. History, .. Enumerable.Range(1, rows).Select(n => "new output " + (History.Count + n).ToString(CultureInfo.InvariantCulture))];
        foreach (var stream in _streams.ToArray())
        {
            stream.HistoryGrew(rows);
        }
    }

    /// <summary>Switches the pane to the alternate screen while a stream is open: its next frame has Alt set.</summary>
    public void EnterAlternateScreen()
    {
        foreach (var stream in _streams.ToArray())
        {
            stream.EnteredAlternateScreen();
        }
    }

    /// <summary>When true, the streams are read-only previews: keys, text and paste are refused and nothing is recorded in <see cref="Sent"/>.</summary>
    public bool ReadOnly { get; set; }

    /// <summary>What the streams say in <see cref="IOpenTerminalPane.StartedBySindri"/>.</summary>
    public bool StartedBySindri { get; set; }

    /// <summary>What the streams say in <see cref="IOpenTerminalPane.Resizable"/>.</summary>
    public bool Resizable { get; set; }

    /// <summary>What the streams were sent, in order: 'key:Enter', 'text:hi', 'paste:…', 'size:120x36', 'scroll:5' (the offset after the clamp), 'attention:Visible'.</summary>
    public IList<string> Sent { get; } = [];

    /// <summary>The number of streams disposed (a dispose detaches only).</summary>
    public int Detached { get; private set; }

    /// <summary>A source over the frames of the recorded Claude Code session.</summary>
    /// <returns>The source.</returns>
    public static FakeTerminalPaneSource FromFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "terminal-ws", "claude-session.jsonl");
        var frames = new List<TerminalFrame>();
        string session = "fx", socket = "sindri-launch", pane = "%0";
        foreach (var line in File.ReadLines(path))
        {
            using var doc = JsonDocument.Parse(line);
            var msg = doc.RootElement.GetProperty("msg");
            switch (msg.GetProperty("t").GetString())
            {
                case "ready":
                    var h = msg.GetProperty("host");
                    (socket, session, pane) = (h.GetProperty("socket").GetString()!, h.GetProperty("session").GetString()!, h.GetProperty("pane").GetString()!);
                    break;
                case "frame":
                    var cursor = msg.GetProperty("cursor");
                    frames.Add(new TerminalFrame(
                        msg.GetProperty("seq").GetInt64(),
                        [.. msg.GetProperty("rows").EnumerateArray().Select(r => r.GetString()!)],
                        cursor.GetProperty("x").GetInt32(), cursor.GetProperty("y").GetInt32(),
                        msg.GetProperty("w").GetInt32(), msg.GetProperty("h").GetInt32(),
                        msg.GetProperty("alt").GetInt32() == 1, msg.GetProperty("inMode").GetInt32() == 1, msg.GetProperty("dead").GetInt32() == 1)
                    {
                        Back = msg.GetProperty("back").GetInt32(),
                        Hist = msg.GetProperty("hist").GetInt32(),
                    });
                    break;
                default:
                    break;
            }
        }

        return new FakeTerminalPaneSource(new TerminalHost(socket, session, pane), frames);
    }

    /// <inheritdoc/>
    public ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IOpenTerminalPane>>(OpenFails is { } error ? error : new Stream(this));

    private sealed class Stream : IOpenTerminalPane
    {
        private readonly FakeTerminalPaneSource _owner;
        private readonly Channel<TerminalFrame> _frames = Channel.CreateUnbounded<TerminalFrame>();
        private int _next;
        private TerminalFrame? _last;
        private string _typed = string.Empty;
        private int _back;
        private bool _alt;
        private long _seq;

        public Stream(FakeTerminalPaneSource owner)
        {
            _owner = owner;
            _owner._streams.Add(this);
            Capture();
        }

        public TerminalHost Host => _owner.Host;

        public bool ReadOnly => _owner.ReadOnly;

        public bool StartedBySindri => _owner.StartedBySindri;

        public bool Resizable => _owner.Resizable;

        public void Attend(PaneAttention attention) => _owner.Sent.Add("attention:" + attention.ToString());

        public async IAsyncEnumerable<TerminalFrame> Frames([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            while (await _frames.Reader.WaitToReadAsync(cancellationToken))
            {
                while (_frames.Reader.TryRead(out var frame))
                {
                    yield return frame;
                    if (_owner.CaptureTimesOut)
                    {
                        throw new OperationCanceledException("the capture hit its call budget");
                    }

                    if (frame.Dead)
                    {
                        yield break;
                    }
                }
            }
        }

        public ValueTask<Result<Unit>> SendKey(string key, CancellationToken cancellationToken)
        {
            if (_owner.ReadOnly)
            {
                return Refuse("the pane is a read-only preview");
            }

            if (_owner.SendTimesOut)
            {
                throw new OperationCanceledException("the send hit its call budget");
            }

            var checkedKey = TerminalKeys.Check(key);
            if (checkedKey.IsError)
            {
                return ValueTask.FromResult(checkedKey);
            }

            return Sent($"key:{key}");
        }

        public ValueTask<Result<Unit>> SendText(string text, CancellationToken cancellationToken)
        {
            if (_owner.ReadOnly)
            {
                return Refuse("the pane is a read-only preview");
            }

            if (_owner.SendTimesOut)
            {
                throw new OperationCanceledException("the send hit its call budget");
            }

            if (text.Length > 4096)
            {
                return Refuse("text is over 4 KiB");
            }

            if (_owner.TextHeld is { } held)
            {
                return Held(held, $"text:{text}", cancellationToken);
            }

            if (!_owner.EchoText || _last is null)
            {
                return Sent($"text:{text}");
            }

            _typed += text;
            _owner.Sent.Add($"text:{text}");
            var rows = _last.Rows.ToList();
            rows[0] += _typed;
            _last = _last with { Rows = rows };
            _back = 0;
            Emit();
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> Paste(string text, CancellationToken cancellationToken) =>
            _owner.ReadOnly ? Refuse("the pane is a read-only preview") : text.Length > 256 * 1024 ? Refuse("paste is over 256 KiB") : Sent($"paste:{text}");

        public ValueTask<Result<Unit>> Resize(HostSize size, CancellationToken cancellationToken)
        {
            if (size.Cols is < 20 or > 400 || size.Rows is < 5 or > 200)
            {
                return Refuse("size is out of range");
            }

            _owner.Sent.Add(string.Create(CultureInfo.InvariantCulture, $"size:{size.Cols}x{size.Rows}"));
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> Scroll(int back, CancellationToken cancellationToken)
        {
            if (_alt || _last is { Alt: true })
            {
                return ValueTask.FromResult<Result<Unit>>(Unit.Value);   // the alternate screen has no scrollback
            }

            _back = Math.Clamp(back, 0, _owner.History.Count);
            _owner.Sent.Add(string.Create(CultureInfo.InvariantCulture, $"scroll:{_back}"));
            Emit();
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> Wheel(int delta, int col, int row, CancellationToken cancellationToken)
        {
            if (delta == 0)
            {
                return ValueTask.FromResult<Result<Unit>>(Unit.Value);
            }

            if (!_alt && _last is not { Alt: true })
            {
                if (_owner.History.Count == 0)
                {
                    return ValueTask.FromResult<Result<Unit>>(Unit.Value);
                }

                _back = Math.Clamp(_back + delta, 0, _owner.History.Count);
                _owner.Sent.Add(string.Create(CultureInfo.InvariantCulture, $"wheel:{delta}@{col},{row}"));
                Emit();
                return ValueTask.FromResult<Result<Unit>>(Unit.Value);
            }

            if (_owner.ReadOnly)
            {
                return Refuse("the pane is a read-only preview");
            }

            _owner.Sent.Add(string.Create(CultureInfo.InvariantCulture, $"wheel:{delta}@{col},{row}"));
            Emit();
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        /// <summary>New output scrolled the screen up by <paramref name="rows"/>: a scrolled view moves with it and keeps its lines.</summary>
        /// <param name="rows">How many rows.</param>
        public void HistoryGrew(int rows)
        {
            if (!_alt && _back > 0)
            {
                _back += rows;
            }

            Emit();
        }

        /// <summary>The app switched to the alternate screen: the scroll offset is dropped.</summary>
        public void EnteredAlternateScreen()
        {
            _alt = true;
            _back = 0;
            Emit();
        }

        public ValueTask DisposeAsync()
        {
            _ = _owner._streams.Remove(this);
            _owner.Detached++;
            _ = _frames.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }

        private static ValueTask<Result<Unit>> Refuse(string why) =>
            ValueTask.FromResult<Result<Unit>>(SindriErrors.InvalidInput.With(why));

        private ValueTask<Result<Unit>> Sent(string what)
        {
            _owner.Sent.Add(what);
            if (_back > 0)
            {
                _back = 0;
                Emit();   // back to the live screen; the script does not advance
            }
            else
            {
                Capture();
            }

            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        private async ValueTask<Result<Unit>> Held(Task held, string what, CancellationToken cancellationToken)
        {
            _ = _owner._textWaiting.TrySetResult();
            await held.WaitAsync(cancellationToken);
            return await Sent(what);
        }

        private void Capture()
        {
            if (_next < _owner._script.Count)
            {
                _last = _owner._script[_next++];
                Emit();
            }
        }

        /// <summary>Writes the current frame: the live one, or the window of history and screen rows at the scroll offset.</summary>
        private void Emit()
        {
            if (_last is null)
            {
                return;
            }

            var alt = _alt || _last.Alt;
            var hist = alt ? 0 : _owner.History.Count;
            var back = alt ? 0 : Math.Clamp(_back, 0, hist);
            _back = back;
            var rows = back == 0 ? _last.Rows : [.. _owner.History.Concat(_last.Rows).Skip(hist - back).Take(_last.Height)];
            _ = _frames.Writer.TryWrite(_last with { Seq = ++_seq, Rows = rows, Alt = alt, Back = back, Hist = hist });
        }
    }
}
