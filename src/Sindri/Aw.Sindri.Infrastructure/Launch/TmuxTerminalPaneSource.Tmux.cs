using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The tmux calls of a pane stream: the pane's facts, one allowlisted client call under the 5 s budget, and its output.</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
        /// <summary>
        /// The cursor, size and mode facts of the pane, or null when tmux or the pane is gone. A pane id is unique only while its tmux server lives: a server that was
        /// restarted on the same socket gives the id to another pane. So the first answer's server pid ('#{pid}') is kept, and an answer from another server is "gone":
        /// a pane paused off screen (<see cref="PaneAttention.Hidden"/>) never comes back showing, or typing into, another session's pane. While polling, there is at most
        /// a one-tick gap (67 ms when focused at 15 Hz, 200 ms when visible at 5 Hz) between a server swap and the next <see cref="Facts"/> capture setting <see cref="_gone"/>.
        /// </summary>
        internal async ValueTask<PaneFacts?> Facts(CancellationToken cancellationToken)
        {
            const string format = "#{cursor_x} #{cursor_y} #{pane_width} #{pane_height} #{pane_in_mode} #{alternate_on} #{pane_dead} #{history_size} #{history_limit} #{pid} #{mouse_any_flag} #{mouse_sgr_flag} #{destroy-unattached},#{exit-unattached} #{pane_id}";
            var run = await Call(["display-message", "-p", "-t", target.Pane, format], stdin: null, cancellationToken).ConfigureAwait(false);
            if (run.ExitCode != 0)
            {
                return null;
            }

            var parts = Extras(run.Output.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (parts.Length < 10 || !parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                return null;
            }

            var n = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            var first = Interlocked.CompareExchange(ref _server, n[9], 0);
            if (first != 0 && first != n[9])
            {
                Volatile.Write(ref _gone, true);   // and no key, text or paste goes to that server either
                return null;   // another tmux server answers on this socket: the pane this stream opened is gone
            }

            var mouseAny = n.Length > 10 && n[10] == 1;
            var mouseSgr = n.Length > 11 && n[11] == 1;
            return new PaneFacts(n[0], n[1], n[2], n[3], n[4] == 1, n[5] == 1, n[6] == 1, n[7], n[8], mouseAny, mouseSgr);
        }

        // The two facts that are not numbers end the line: the pane's id, and whether tmux destroys sessions nobody is attached to.
        private string[] Extras(string[] parts)
        {
            if (parts is [.., ['%', ..] paneId])   // the target may name a session: output lines name the pane
            {
                parts = parts[..^1];
                _paneId = paneId;
                if (Control is { } control)
                {
                    control.PaneId = paneId;
                }
            }

            if (parts is [.., { } unattached] && unattached.Contains(',', StringComparison.Ordinal))
            {
                parts = parts[..^1];
                // else our detach could destroy the agent's session
                _mayAttach = string.Equals(unattached, "off,0", StringComparison.Ordinal) || string.Equals(unattached, "0,0", StringComparison.Ordinal);
            }

            return parts;
        }

        private static List<string> Rows(string output, int height)
        {
            var rows = output.Split('\n').ToList();
            if (rows.Count > 0 && rows[^1].Length == 0)
            {
                rows.RemoveAt(rows.Count - 1);
            }

            while (rows.Count < height)
            {
                rows.Add(string.Empty);
            }

            return rows.Count > height && height > 0 ? rows[..height] : rows;
        }

        // Every producer shares this gate. Only the frame pump consumes the pending refresh.
        private void WakeCapture()
        {
            lock (_view)
            {
                if (!_closed && _kick.CurrentCount == 0)
                {
                    _ = _kick.Release();
                }
            }
        }

        /// <summary>A key, text or paste that went through returns the view to the live screen and wakes capture.</summary>
        private Result<Unit> Live(Result<Unit> sent)
        {
            if (sent.IsSuccess)
            {
                lock (_view) { _back = 0; }
                Pressed();
                WakeCapture();
            }

            return sent;
        }

        /// <summary>
        /// A call that writes into the pane or its window. Over the control client it reaches the server that client was asked about when it attached; a spawned call
        /// goes by the socket path, so tmux is asked by path first, and only the pane's own server is sent to.
        /// </summary>
        private async ValueTask<Result<Unit>> Typed(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _gone))
            {
                return SindriErrors.AgentPaneGone.With("another tmux server answers on the pane's socket");
            }

            var run = await ViaClient(args, stdin, cancellationToken).ConfigureAwait(false);
            if (run is null)
            {
                var same = await SameServer(cancellationToken).ConfigureAwait(false);
                if (same.IsError)
                {
                    return same;
                }

                run = await Spawn(args, stdin, cancellationToken).ConfigureAwait(false);
            }

            Volatile.Write(ref _unanswered, run.Value.ExitCode is TimedOut or NotStarted);
            return Sent(run.Value);
        }

        private async ValueTask<Result<Unit>> SameServer(CancellationToken cancellationToken)
        {
            if (_server == 0)
            {
                return Unit.Value;
            }

            var run = await Spawned(["display-message", "-p", "-t", target.Pane, "#{pid}"], stdin: null, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _unanswered, run.ExitCode is TimedOut or NotStarted);
            if (run.ExitCode != 0 || !int.TryParse(run.Output, NumberStyles.None, CultureInfo.InvariantCulture, out var answering))
            {
                return SindriErrors.AgentPaneUnknown.With("tmux did not say which server answers on the pane's socket");
            }

            if (answering != _server)
            {
                Volatile.Write(ref _gone, true);
                return SindriErrors.AgentPaneGone.With("another tmux server answers on the pane's socket");
            }

            return Unit.Value;
        }

        private static Result<Unit> Sent(TmuxOutput run)
        {
            if (run.ExitCode == TimedOut)
            {
                return SindriErrors.AgentPaneUnknown.With("tmux took too long to answer");
            }

            if (run.ExitCode != 0)
            {
                return SindriErrors.AgentPaneGone.With("tmux refused the call");
            }

            return Unit.Value;
        }

        /// <summary>Whether the last tmux call did not start or ran out of its budget: its failure then says nothing about the pane.</summary>
        internal bool Unanswered => Volatile.Read(ref _unanswered);

        // why: the socket reads a cancel that is not its own as the source's call budget and closes with 4017, try again (#6261)
        private void StopIfUnanswered()
        {
            if (Unanswered)
            {
                throw new OperationCanceledException("tmux did not answer");
            }
        }

        private async Task<TmuxOutput> Call(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken)
        {
            var run = await Run(args, stdin, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _unanswered, run.ExitCode is TimedOut or NotStarted);
            return run;
        }

        private async Task<TmuxOutput> Run(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken) =>
            await ViaClient(args, stdin, cancellationToken).ConfigureAwait(false) ?? await Spawn(args, stdin, cancellationToken).ConfigureAwait(false);

        // keys and a paste are the person's own input: it goes to the live screen, never to copy mode (the wheel asks tmux itself, and leaves it)
        private IReadOnlyList<IReadOnlyList<string>> Calls(IReadOnlyList<string> args) =>
            string.Equals(args[0], "send-keys", StringComparison.Ordinal) || string.Equals(args[0], "paste-buffer", StringComparison.Ordinal) ? [TmuxControlCommand.LeaveMode(target.Pane), args] : [args];

        /// <summary>The call's answer without a new process, a refusal included, or null when it has to be spawned.</summary>
        private async ValueTask<TmuxOutput?> ViaClient(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken)
        {
            var calls = Calls(args);
            var list = target.Foreign ? TmuxList.Foreign : TmuxList.Launch;
            if (calls.Any(call => TmuxAllowlist.Check(list, call).IsError))
            {
                return new TmuxOutput(2, string.Empty);
            }

            return stdin is null && args is not [.., "-l", "--", _] and ["display-message" or "capture-pane" or "send-keys", ..]
                ? await Piped(calls, cancellationToken).ConfigureAwait(false)
                : null;
        }

        // one tmux command: ';' as its own argument joins the two, so nothing comes between them
        private Task<TmuxOutput> Spawn(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken)
        {
            var calls = Calls(args);
            return Spawned([.. calls[0], .. calls.Skip(1).SelectMany(static call => (string[])[";", .. call])], stdin, cancellationToken);
        }

        private async Task<TmuxOutput> Spawned(IReadOnlyList<string> args, string? stdin, CancellationToken cancellationToken)
        {
            var socketArgs = target.SocketIsPath ? new[] { "-S", target.Socket } : ["-L", target.Socket];
            var extra = options.TmuxTmpDir is { } tmp ? new Dictionary<string, string?>(StringComparer.Ordinal) { ["TMUX_TMPDIR"] = tmp } : null;
            var start = ChildEnvironment.Start(options.Executable, [.. socketArgs, .. args], extra);
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.RedirectStandardInput = stdin is not null;
            _ = start.Environment.Remove("TMUX");   // a pane's own server is never ours
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(_callBudget);
            Process process;
            try
            {
                process = Process.Start(start) ?? throw new Win32Exception("tmux did not start");
            }
            catch (Win32Exception)
            {
                return new TmuxOutput(NotStarted, string.Empty);
            }

            using (process)
            {
                try
                {
                    return await Collect(process, stdin, deadline.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // The 5 s budget fired, not the caller: a failed call (the stream closes with 4016 or the key is refused), never a silent cancel.
                    return new TmuxOutput(TimedOut, string.Empty);
                }
            }
        }

        /// <summary>Writes stdin, reads stdout and waits for the exit; a cancel kills the client, so no tmux client is left running.</summary>
        private static async Task<TmuxOutput> Collect(Process process, string? stdin, CancellationToken cancellationToken)
        {
            try
            {
                if (stdin is not null)
                {
                    await process.StandardInput.WriteAsync(stdin.AsMemory(), cancellationToken).ConfigureAwait(false);
                    process.StandardInput.Close();
                }

                var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
                _ = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                return new TmuxOutput(process.ExitCode, (await output.ConfigureAwait(false)).TrimEnd('\n'));
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                    // it ended between the cancel and the kill
                }

                throw;
            }
        }
    }

    private sealed record PaneFacts(int CursorX, int CursorY, int Width, int Height, bool InMode, bool Alt, bool Dead, int Hist, int Limit, bool MouseAny = false, bool MouseSgr = false)
    {
        public string Signature => string.Create(CultureInfo.InvariantCulture, $"|{CursorX},{CursorY},{Width},{Height},{InMode},{Alt},{Dead}");
    }

    private readonly record struct TmuxOutput(int ExitCode, string Output);
}
