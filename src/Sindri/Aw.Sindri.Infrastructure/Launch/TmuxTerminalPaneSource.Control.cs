using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>A pane stream over its session's control client (<see cref="TmuxTerminalPaneSource"/>, continued): no process per key or capture, and output wakes the capture.</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    /// <summary>Ends the control clients: Sindri is stopping.</summary>
    public void Dispose() => _hub.Dispose();

    /// <summary>Whether the stream's control client attached; false when it has none.</summary>
    internal static Task<bool> ControlReady(IOpenTerminalPane pane) => ((PaneStream)pane).Control?.Ready ?? Task.FromResult(false);

    /// <summary>Ends at the next output tmux reports for the stream's pane.</summary>
    internal static Task NextOutput(IOpenTerminalPane pane) => ((PaneStream)pane).Control?.NextOutput() ?? Task.CompletedTask;

    private sealed partial class PaneStream
    {
        // The least time between two captures that output asked for, so a pane that never stops writing does not spin the pump.
        private static readonly TimeSpan _focusedFloor = TimeSpan.FromMilliseconds(16);
        private static readonly TimeSpan _visibleFloor = TimeSpan.FromMilliseconds(100);
        private long _captured;
        private int _wrote;
        private bool _closed;
        private string? _paneId;
        private bool _mayAttach;

        internal TmuxControlLease? Control { get; private set; }

        internal void Join(TmuxControlHub hub)
        {
            if (!_mayAttach)
            {
                return;
            }

            Control = hub.Join(target, Wrote);
            Control.PaneId = _paneId;
        }

        private void Wrote()
        {
            if ((PaneAttention)Volatile.Read(ref _attention) != PaneAttention.Hidden)
            {
                Volatile.Write(ref _wrote, 1);
                WakeCapture();
            }
        }

        // The first output after a quiet spell is captured at once; the next one waits out the floor.
        private async ValueTask Pace(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _wrote, 0) == 1)
            {
                var floor = (PaneAttention)Volatile.Read(ref _attention) == PaneAttention.Focused ? _focusedFloor : _visibleFloor;
                var wait = floor - TimeProvider.System.GetElapsedTime(_captured);
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                }
            }

            _captured = TimeProvider.System.GetTimestamp();
        }

        // Typed text is hex on the pipe, so none of it can be read as a command; spawned it is one literal argument.
        private async ValueTask<Result<Unit>> Literal(string text, CancellationToken cancellationToken)
        {
            if (!Volatile.Read(ref _gone) && await Piped(TmuxControlCommand.Type(target.Pane, text), cancellationToken).ConfigureAwait(false) is { } piped)
            {
                return Sent(piped);
            }

            return await Typed(["send-keys", "-t", target.Pane, "-l", "--", EscapeTrailingSemicolon(text)], stdin: null, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// The calls over the control client, or null when they must be spawned: no client, nothing written, or a read that failed (the spawned
        /// call tells a lost pane from a lost client). Keys that may have reached tmux are never sent again.
        /// </summary>
        private async ValueTask<TmuxOutput?> Piped(IReadOnlyList<IReadOnlyList<string>> calls, CancellationToken cancellationToken)
        {
            if (Control?.Client is not { } client)
            {
                return null;
            }

            var list = target.Foreign ? TmuxList.Foreign : TmuxList.Launch;
            var lines = new List<TmuxControlLine>(calls.Count);
            foreach (var call in calls)
            {
                if (TmuxControlLine.From(list, call) is not { } line)
                {
                    return null;
                }

                lines.Add(line);
            }

            var answer = await client.Run(lines, cancellationToken).ConfigureAwait(false);
            if (answer.Ok)
            {
                return new TmuxOutput(0, string.Join('\n', answer.Replies.SelectMany(static r => r.Lines)).TrimEnd('\n'));
            }

            var keys = string.Equals(calls[0][0], "send-keys", StringComparison.Ordinal);
            return !keys || answer.State == TmuxControlState.NotSent ? null : new TmuxOutput(answer.State == TmuxControlState.Unknown ? TimedOut : 1, string.Empty);
        }
    }
}
