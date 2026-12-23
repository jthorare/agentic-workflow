using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The size a pane stream gives its window, and what the window goes back to when the stream closes (<see cref="TmuxWindowSize"/>).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
#pragma warning disable CA2213 // The stream borrows the window. TmuxWindowSizes.Leave disposes it after the last stream releases it.
        private TmuxWindowSize? _window;   // set at the first resize; a stream that never resizes changes nothing
#pragma warning restore CA2213
        private int _windowServer;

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

            if (_window is null)
            {
                _windowServer = Volatile.Read(ref _server);
                _window = sizes.Enter(target, _windowServer);
            }

            await _window.Turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var found = await WindowSize(cancellationToken).ConfigureAwait(false);

                // why: a view that closes now still waits for the answer (5 s at most), or tmux could have a size nobody remembers giving
                var resized = await Typed(ResizeArgs(newSize), stdin: null, CancellationToken.None).ConfigureAwait(false);
                if (resized.IsSuccess)
                {
                    _window.Gave(this, found, newSize);
                    WakeCapture();
                }

                return resized;
            }
            finally
            {
                _ = _window.Turn.Release();
            }
        }

        private async ValueTask LetGoOfSize()
        {
            if (_window is not { } window)
            {
                return;
            }

            await window.Turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                var (back, free) = window.Left(this, await WindowSize(CancellationToken.None).ConfigureAwait(false));

                // why: a detached session has no client for 'latest' to follow, so the size is put back first
                if (back is { } size)
                {
                    _ = await Typed(ResizeArgs(size), stdin: null, CancellationToken.None).ConfigureAwait(false);
                }

                if (free)
                {
                    _ = await Call(["set-option", "-w", "-t", target.Session, "window-size", "latest"], stdin: null, CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                _ = window.Turn.Release();
            }

            _window = null;
            sizes.Leave(target, _windowServer);
        }

        private string[] ResizeArgs(HostSize size) =>
            ["resize-window", "-t", target.Session, "-x", size.Cols.ToString(CultureInfo.InvariantCulture), "-y", size.Rows.ToString(CultureInfo.InvariantCulture)];

        /// <summary>The size of the session's window, or null when tmux can't say or another server answers now.</summary>
        private async ValueTask<HostSize?> WindowSize(CancellationToken cancellationToken)
        {
            var run = await Call(["display-message", "-p", "-t", target.Session, "#{window_width} #{window_height} #{pid}"], stdin: null, cancellationToken).ConfigureAwait(false);
            var server = Volatile.Read(ref _server);
            return run.ExitCode == 0
                && run.Output.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var w, var h, var pid]
                && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var cols)
                && int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var rows)
                && int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out var answering)
                && (server == 0 || server == answering)
                    ? new HostSize(cols, rows)
                    : null;
        }
    }
}
