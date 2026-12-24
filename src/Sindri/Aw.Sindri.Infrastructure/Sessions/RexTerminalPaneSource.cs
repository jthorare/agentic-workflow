using System.Runtime.CompilerServices;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The Rex <see cref="ITerminalPaneSource"/> (boards spec PR 4, F6): shows one Rex block by polling `rex capture &lt;block&gt;` at the rate <see cref="TerminalPoll"/> gives, and types with
/// `rex send` and `rex send-key` (<see cref="RexArgv"/>). The session's id is the Rex block id. Before it attaches it reads the block with `rex block inspect`
/// (<see cref="RexBlockFacts"/>): only a live agent block takes keys; any other block opens as a read-only preview (<see cref="IOpenTerminalPane.ReadOnly"/>), and the view offers Open in Rex.
/// It never starts a Rex server and logs no frame or key. A test gives a long tick in place of the poll rate's wait, so only a key can make the next capture.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
/// <param name="tick">The wait between two captures in place of the poll rate's; null outside tests.</param>
/// <param name="clock">The clock every wait between captures runs on; null: the system's (a test moves its own).</param>
internal sealed class RexTerminalPaneSource(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null, TimeSpan? tick = null, TimeProvider? clock = null) : ITerminalPaneSource
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);

    /// <inheritdoc/>
    public ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, CancellationToken cancellationToken) =>
        Open(session, size, startedBySindri: false, cancellationToken);

    /// <summary>Opens a block whose session the pane locator knows the start of; a bare block id says nothing about who started it.</summary>
    public async ValueTask<Result<IOpenTerminalPane>> Open(SessionRef session, HostSize? size, bool startedBySindri, CancellationToken cancellationToken)
    {
        var block = session.Id.Value;
        if (!RexBlockId.IsValid(block))
        {
            return SindriErrors.AgentNoPane.With("the id is not a Rex block id");
        }

        if (_cli.Locate() is not { } rex)
        {
            return SindriErrors.AgentNoPane.With("rex is not installed (fix: install the Rex app and its CLI)");
        }

        // The runner is synchronous: its calls leave the caller's thread.
        var facts = await Task.Run(() => _cli.Answers(rex, cancellationToken) ? _cli.Inspect(rex, block, cancellationToken) : null, cancellationToken).ConfigureAwait(false);
        if (facts is null)
        {
            return SindriErrors.AgentPaneGone.With("Rex did not answer, or it does not know that block");
        }

        return new BlockStream(_cli, rex, block, facts, size?.Cols ?? 120, size?.Rows ?? 40, tick, clock ?? TimeProvider.System) { StartedBySindri = startedBySindri };
    }

    // Rex says nothing when a block writes, and the capture right after a key often runs before the program drew the echo. So after a key the
    // pane is captured again after these growing waits; without them the echo waits for the next tick (issue 5742). All of them run, also when
    // the screen changed: a spinner or the echo of the key before changes it too. A new key starts them over, so a pane has one schedule.
    private sealed class EchoChase
    {
        private static readonly int[] _waits = [20, 40, 80, 160];   // milliseconds
        private int _key;   // the key this chase is for
        private int _step = _waits.Length;

        /// <summary>The wait before the next close capture, or null for the calm rhythm.</summary>
        /// <param name="key">The keys typed when the capture that just ended began.</param>
        public TimeSpan? After(int key)
        {
            if (key != _key)
            {
                (_key, _step) = (key, 0);
            }

            return _step < _waits.Length ? TimeSpan.FromMilliseconds(_waits[_step++]) : null;
        }
    }

    private sealed class BlockStream(RexCli cli, RexBinary rex, string block, RexBlockFacts facts, int cols, int visibleRows, TimeSpan? tick, TimeProvider clock) : IOpenTerminalPane
    {
        private static readonly TimeSpan _closest = TimeSpan.FromMilliseconds(20);   // between the starts of two captures, however fast the keys come
        private readonly SemaphoreSlim _kick = new(0, 1);   // one capture pending at most, however many keys asked
        private readonly Lock _waking = new();
        private int _attention = (int)PaneAttention.Focused;
        private int _cols = cols;
        private int _rows = visibleRows;
        private long _seq;
        private int _keys;   // keys, texts and pastes typed: the pump chases the echo of the newest one
        private long _began;   // when the last capture started (the pump only)

        public TerminalHost Host { get; } = new("rex", facts.Session, block);

        public bool ReadOnly { get; } = !facts.CanAttach;

        public bool StartedBySindri { get; init; }

        public void Attend(PaneAttention attention)
        {
            if (Interlocked.Exchange(ref _attention, (int)attention) != (int)attention)
            {
                Wake();
            }
        }

        public async IAsyncEnumerable<TerminalFrame> Frames([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            string? last = null;   // a new reader gets the current screen at once
            var chase = new EchoChase();
            while (!cancellationToken.IsCancellationRequested)
            {
                await Spaced(cancellationToken).ConfigureAwait(false);
                var keys = Volatile.Read(ref _keys);   // before the capture: only one that began after a key speaks for it
                var captured = await Task.Run(() => cli.Call(rex, RexArgv.Capture(facts.Session, block), standardInput: null, cancellationToken), cancellationToken).ConfigureAwait(false);
                if (captured is null)
                {
                    yield break;   // Rex or the block went away: the socket closes with 4016
                }

                var attention = (PaneAttention)Volatile.Read(ref _attention);
                var step = TerminalPoll.Next(attention, changed: !string.Equals(captured, last, StringComparison.Ordinal));
                if (step.Emit)
                {
                    last = captured;
                    var rows = Rows(captured, Volatile.Read(ref _rows));

                    // `rex capture` returns full scrollback: slice to the live bottom viewport so the pane shows the active screen.
                    yield return new TerminalFrame(Interlocked.Increment(ref _seq), rows, CursorX: 0, CursorY: rows.Count - 1, Volatile.Read(ref _cols), rows.Count, Alt: false, InMode: false, Dead: false);
                }

                // Cap subprocess-based Rex polling (350ms focused, 1500ms visible) so a multi-pane wall doesn't fork 45+ rex processes/sec.
                var close = chase.After(keys);
                var wait = RexWait(attention, step.Wait) is { } rate ? close ?? tick ?? rate : (TimeSpan?)null;
                await Rest(wait ?? Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
        }

        public async ValueTask<Result<Unit>> SendKey(string key, CancellationToken cancellationToken)
        {
            var named = TerminalKeys.Check(key);
            return named.IsError ? named : await Typed(RexArgv.SendKey(facts.Session, block, key), standardInput: null, cancellationToken).ConfigureAwait(false);
        }

        public async ValueTask<Result<Unit>> SendText(string text, CancellationToken cancellationToken)
        {
            if (Encoding.UTF8.GetByteCount(text) > 4096)
            {
                return SindriErrors.InvalidInput.With("Typed text is over 4 KiB");
            }

            return text.Length == 0 && !ReadOnly ? Unit.Value : await Typed(RexArgv.Send(facts.Session, block), text, cancellationToken).ConfigureAwait(false);
        }

        public async ValueTask<Result<Unit>> Paste(string text, CancellationToken cancellationToken)
        {
            if (Encoding.UTF8.GetByteCount(text) > 256 * 1024)
            {
                return SindriErrors.InvalidInput.With("A paste is over 256 KiB");
            }

            return await Typed(RexArgv.Send(facts.Session, block), text, cancellationToken).ConfigureAwait(false);   // `rex send` has no bracketed paste: a paste is typed text
        }

        public ValueTask<Result<Unit>> Resize(HostSize newSize, CancellationToken cancellationToken)
        {
            if (newSize.Cols is < 20 or > 400 || newSize.Rows is < 5 or > 200)
            {
                return ValueTask.FromResult<Result<Unit>>(SindriErrors.InvalidInput.With("A size is 20 to 400 columns and 5 to 200 rows"));
            }

            _ = Interlocked.Exchange(ref _cols, newSize.Cols);   // only how Sindri draws changes: Rex owns the block's size
            _ = Interlocked.Exchange(ref _rows, newSize.Rows);
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        // `rex capture` shows the live screen only: there is no history to show, so the offset stays 0.
        public ValueTask<Result<Unit>> Scroll(int back, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);

        public ValueTask<Result<Unit>> Wheel(int delta, int col, int row, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);

        public ValueTask DisposeAsync()
        {
            _kick.Dispose();
            return ValueTask.CompletedTask;   // detaching is dropping the polling: nothing in Rex is closed
        }

        /// <summary>One typing call. A read-only preview refuses it before `rex` runs; a call Rex refuses is SND-AGENT-016, like a tmux pane that went away.</summary>
        private async ValueTask<Result<Unit>> Typed(string[] arguments, string? standardInput, CancellationToken cancellationToken)
        {
            if (ReadOnly)
            {
                return SindriErrors.RexUnavailable.With("Sindri shows this Rex block read-only: it is not a live agent block (fix: Open in Rex and type there)");
            }

            if (await Task.Run(() => cli.Call(rex, arguments, standardInput, cancellationToken), cancellationToken).ConfigureAwait(false) is null)
            {
                return SindriErrors.AgentPaneGone.With("rex refused the call");
            }

            _ = Interlocked.Increment(ref _keys);
            Wake();   // capture right away instead of waiting for the next tick
            return Unit.Value;
        }

        // A held key wakes the pump faster than a capture is worth: the next one starts no sooner than the shortest wait after the last one.
        private async ValueTask Spaced(CancellationToken cancellationToken)
        {
            var early = _closest - clock.GetElapsedTime(_began);
            if (early > TimeSpan.Zero)
            {
                await Task.Delay(early, clock, cancellationToken).ConfigureAwait(false);
            }

            _began = clock.GetTimestamp();
        }

        // Until a key or a change of attention asks for a capture, or the wait is over.
        private async ValueTask Rest(TimeSpan wait, CancellationToken cancellationToken)
        {
            using var due = new CancellationTokenSource(wait, clock);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, due.Token);
            try
            {
                await _kick.WaitAsync(either.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // the wait is over
            }
        }

        private void Wake()
        {
            lock (_waking)
            {
                if (_kick.CurrentCount == 0)
                {
                    _ = _kick.Release();
                }
            }
        }

        private static TimeSpan? RexWait(PaneAttention attention, TimeSpan? baseWait) => (attention, baseWait) switch
        {
            (_, null) => null,
            (PaneAttention.Focused, { } w) => w < TimeSpan.FromMilliseconds(350) ? TimeSpan.FromMilliseconds(350) : w,
            (_, { } w) => w < TimeSpan.FromMilliseconds(1500) ? TimeSpan.FromMilliseconds(1500) : w,
        };

        private static List<string> Rows(string output, int maxRows)
        {
            var rows = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
            while (rows.Count > 1 && rows[^1].Length == 0)
            {
                rows.RemoveAt(rows.Count - 1);
            }

            if (maxRows > 0 && rows.Count > maxRows)
            {
                return rows.GetRange(rows.Count - maxRows, maxRows);
            }

            return rows;
        }
    }
}
