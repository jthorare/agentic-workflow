using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What a pane stream writes into tmux, and only into the pane's own server (<see cref="TmuxTerminalPaneSource"/>, continued).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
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
                // why: a client still on the pane's server keeps the view live, so only this command is refused; with none, the stream is done
                if (OwnClient is null)
                {
                    Volatile.Write(ref _gone, true);
                }

                return SindriErrors.AgentPaneGone.With("another tmux server answers on the pane's socket");
            }

            return Unit.Value;
        }
    }
}
