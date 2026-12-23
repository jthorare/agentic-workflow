using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The tmux <see cref="ITerminalPaneSource"/> (agents spec §15.7, way C): polls 'capture-pane -e -p' on one pane id only while the stream is open, at the rate
/// <see cref="TerminalPoll"/> gives for the pane's attention (15 a second with focus, 5 on screen, none off screen), and types with 'send-keys' and 'paste-buffer -p' through the
/// a buffer of each paste's own (<see cref="TmuxPasteBuffer"/>). Every call passes <see cref="TmuxAllowlist"/> first and drops TMUX from
/// its environment. It never attaches, never enters copy-mode and never resizes a foreign window. It logs no frame or key.
/// </summary>
internal sealed partial class TmuxTerminalPaneSource(TmuxHostOptions options, ITerminalPaneLocator locator, Action<string>? warn = null, TimeProvider? time = null, int clients = 32) : ITerminalPaneSource, IDisposable
{
    private const int TimedOut = 124;   // the exit code timeout(1) uses
    private static readonly TimeSpan _callBudget = TimeSpan.FromSeconds(5);
    private readonly TmuxControlHub _hub = new(options, time ?? TimeProvider.System, warn, clients);

    /// <inheritdoc/>
    public async ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, CancellationToken cancellationToken)
    {
        var found = await locator.Find(session, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

#pragma warning disable CA2000 // disposed in the finally below on every failure path; on success it is handed to the caller
        PaneStream? stream = new(options, found.Value);
#pragma warning restore CA2000
        try
        {
            if (await stream.Facts(cancellationToken).ConfigureAwait(false) is not { } initial)
            {
                return SindriErrors.AgentPaneGone.With("tmux or the session is gone");
            }

            stream.Seed(initial);
            stream.Join(_hub);
            var opened = stream;
            stream = null;   // the caller owns it now
            return opened;
        }
        finally
        {
            if (stream is not null)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Ends the control clients: Sindri is stopping.</summary>
    public void Dispose() => _hub.Dispose();

    /// <summary>Whether the stream's control client attached; false when it has none.</summary>
    internal Task<bool> ControlReady(IOpenTerminalPane pane) => ((PaneStream)pane).Control?.Ready ?? Task.FromResult(false);

    /// <summary>Ends at the next output tmux reports for the stream's pane.</summary>
    internal Task NextOutput(IOpenTerminalPane pane) => ((PaneStream)pane).Control!.NextOutput();

    private sealed partial class PaneStream(TmuxHostOptions options, TerminalTarget target) : IOpenTerminalPane
    {
        private readonly SemaphoreSlim _kick = new(0, 1);
        private readonly Lock _view = new();   // guards _back, _hist, _alt and _seenBack: the pump reads them, the receive loop sets them
        private int _back;   // rows above the live screen the view shows; 0 is live
        private int _hist;   // the history size of the last capture, 0 on the alternate screen
        private bool _alt;
        private int _width;
        private int _height;
        private bool _dead;
        private bool _mouseAny;
        private bool _mouseSgr;
        private int _seenBack;   // the offset of the last capture's rows: a view still there was not scrolled since
        private List<string>? _seen;   // the last capture's rows, which a full history finds again by content (the pump only)
        private long _seq;   // per stream, not per enumeration: a reader that comes back gets the next number, so frames always count up
        private int _attention = (int)PaneAttention.Focused;   // set by the receive loop, read by the pump after each capture
        private int _server;   // the pid of the tmux server that answered first; 0 until then
        private bool _gone;   // set when a later answer came from another server
        private bool _resized;

        public bool ReadOnly => false;

        public void Attend(PaneAttention attention)
        {
            if (Interlocked.Exchange(ref _attention, (int)attention) != (int)attention)
            {
                WakeCapture();   // the new rate starts now: a pane that came back on screen is captured at once
            }
        }

        public TerminalHost Host { get; } = new(target.SocketIsPath ? "path" : target.Socket, target.Session, target.Pane);

        public async IAsyncEnumerable<TerminalFrame> Frames([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            string? last = null;   // a new reader gets the current screen at once
            var kicked = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                await Pace(cancellationToken).ConfigureAwait(false);
                var facts = await Facts(cancellationToken).ConfigureAwait(false);
                if (facts is null)
                {
                    yield break;   // tmux or the session went away, or another server took the socket: the socket closes with 4016
                }

                if (await Capture(facts, cancellationToken).ConfigureAwait(false) is not { } shown)
                {
                    yield break;
                }

                var (rows, back, hist) = shown;
                var signature = string.Join('\n', rows) + facts.Signature + "|" + back.ToString(CultureInfo.InvariantCulture) + "," + hist.ToString(CultureInfo.InvariantCulture);
                var step = TerminalPoll.Next((PaneAttention)Volatile.Read(ref _attention), changed: !string.Equals(signature, last, StringComparison.Ordinal));
                if (step.Emit)
                {
                    last = signature;
                    yield return new TerminalFrame(Interlocked.Increment(ref _seq), rows, facts.CursorX, facts.CursorY, facts.Width, facts.Height, facts.Alt, facts.InMode, facts.Dead) { Back = back, Hist = hist };
                    if (facts.Dead)
                    {
                        yield break;
                    }
                }

                // A visible program may not have drawn the echo yet. Retry once if the wake saw no change.
                var retry = kicked && !step.Emit && step.Wait is not null;
                kicked = await _kick.WaitAsync(retry ? TimeSpan.Zero : step.Wait ?? Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// The rows this capture shows, with its offset and history size, or null when tmux refused it. With a full history it also captures the rows above
        /// the view and holds the view on the last capture's rows by content (issue 3829): no match keeps the offset and sends what is there.
        /// </summary>
        private async ValueTask<(List<string> Rows, int Back, int Hist)?> Capture(PaneFacts facts, CancellationToken cancellationToken)
        {
            var (back, hist, extra) = View(facts);
            string[] captureArgs = back == 0
                ? ["capture-pane", "-e", "-p", "-t", target.Pane]
                : [
                    "capture-pane", "-e", "-p", "-t", target.Pane,
                    "-S", (-(back + extra)).ToString(CultureInfo.InvariantCulture),
                    "-E", (facts.Height - 1 - back).ToString(CultureInfo.InvariantCulture),
                ];
            var captured = await Call(captureArgs, stdin: null, cancellationToken).ConfigureAwait(false);
            if (captured.ExitCode != 0)
            {
                return null;
            }

            var all = Rows(captured.Output, facts.Height + extra);
            var shift = extra > 0 && _seen is { } seen && seen.Count == facts.Height ? ScrollbackShift.Find(seen, all, extra) ?? 0 : 0;
            var rows = all.GetRange(extra - shift, all.Count - extra);
            _seen = rows;
            return (rows, Hold(back, shift), hist);
        }

        public async ValueTask<Result<Unit>> SendKey(string key, CancellationToken cancellationToken)
        {
            var named = TerminalKeys.Check(key);
            if (named.IsError)
            {
                return named;
            }

            return Live(await Typed(["send-keys", "-t", target.Pane, key], stdin: null, cancellationToken).ConfigureAwait(false));
        }

        public async ValueTask<Result<Unit>> SendText(string text, CancellationToken cancellationToken)
        {
            if (Encoding.UTF8.GetByteCount(text) > 4096)
            {
                return SindriErrors.InvalidInput.With("Typed text is over 4 KiB");
            }

            return text.Length == 0
                ? Unit.Value
                : Live(await Literal(text, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>
        /// tmux reads an argument that ends in ';' as a command separator, even after '-l --', and drops that ';' (so "ls;" types "ls"). An argument that ends
        /// in '\;' loses one backslash and keeps the ';', so one more backslash before the last ';' types the text exactly (checked on tmux 3.4 for 0 to 6 backslashes).
        /// </summary>
        private static string EscapeTrailingSemicolon(string text) => text.EndsWith(';') ? string.Concat(text.AsSpan(0, text.Length - 1), "\\;") : text;

        public async ValueTask<Result<Unit>> Paste(string text, CancellationToken cancellationToken)
        {
            if (Encoding.UTF8.GetByteCount(text) > 256 * 1024)
            {
                return SindriErrors.InvalidInput.With("A paste is over 256 KiB");
            }

            var buffer = TmuxPasteBuffer.Name(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))));
            var pasted = false;
            try
            {
                var sent = await Typed(["load-buffer", "-b", buffer, "-"], text, cancellationToken).ConfigureAwait(false);
                if (sent.IsSuccess)
                {
                    sent = Live(await Typed(["paste-buffer", "-p", "-d", "-b", buffer, "-t", target.Pane], stdin: null, cancellationToken).ConfigureAwait(false));
                }

                pasted = sent.IsSuccess;
                return sent;
            }
            finally
            {
                if (!pasted)   // only a paste that went through drops its buffer ('-d'): a failed or cancelled one would leave the clipboard's text in the server
                {
                    _ = await Call(["delete-buffer", "-b", buffer], stdin: null, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        public async ValueTask<Result<Unit>> Resize(HostSize newSize, CancellationToken cancellationToken)
        {
            if (newSize.Cols is < 20 or > 400 || newSize.Rows is < 5 or > 200)
            {
                return SindriErrors.InvalidInput.With("A size is 20 to 400 columns and 5 to 200 rows");
            }

            if (target.Foreign)   // only how Sindri draws changes; a foreign window is never resized
            {
                return Unit.Value;
            }

            var resized = await Typed(
                ["resize-window", "-t", target.Session, "-x", newSize.Cols.ToString(CultureInfo.InvariantCulture), "-y", newSize.Rows.ToString(CultureInfo.InvariantCulture)],
                stdin: null, cancellationToken).ConfigureAwait(false);
            if (resized.IsSuccess)
            {
                Volatile.Write(ref _resized, true);
                WakeCapture();
            }

            return resized;
        }

        /// <summary>
        /// The offset and history size this capture shows. The alternate screen has no scrollback, so entering it drops the offset (leaving it lands live). While
        /// scrolled, rows that arrived since the last capture move the offset with them, so the view stays on the same lines; then it is clamped to the history.
        /// A full history can't count new rows, so a view not scrolled since the last capture also gets the rows to capture above it for the content match.
        /// </summary>
        private (int Back, int Hist, int Extra) View(PaneFacts facts)
        {
            lock (_view)
            {
                _alt = facts.Alt;
                _width = facts.Width;
                _height = facts.Height;
                _dead = facts.Dead;
                _mouseAny = facts.MouseAny;
                _mouseSgr = facts.MouseSgr;
                var hist = facts.Alt ? 0 : facts.Hist;
                var anchored = _back > 0 && _back == _seenBack;   // not scrolled since the last capture, so its rows are where the view was
                if (facts.Alt)
                {
                    _back = 0;
                }
                else if (_back > 0 && hist > _hist)
                {
                    _back += hist - _hist;
                }

                _back = Math.Clamp(_back, 0, hist);
                _hist = hist;
                return (_back, hist, anchored ? ScrollbackShift.Extra(_back, hist, facts.Limit, facts.Height) : 0);
            }
        }

        /// <summary>Moves the offset by the shift the content match found, unless a scroll came in since the capture. Returns the offset of the rows sent.</summary>
        private int Hold(int back, int shift)
        {
            lock (_view)
            {
                if (_back == back)
                {
                    _back = back + shift;
                }

                _seenBack = back + shift;
                return back + shift;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Volatile.Read(ref _resized) && !target.Foreign)
            {
                _ = await Call(["set-option", "-w", "-t", target.Session, "window-size", "latest"], stdin: null, CancellationToken.None).ConfigureAwait(false);
            }
            Control?.Dispose();

            lock (_view)
            {
                _closed = true;   // a late wake from the client must not touch the disposed kick
            }

            _kick.Dispose();
        }
    }
}
