using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Resizing a tmux pane stream's window (<see cref="TmuxTerminalPaneSource"/>, continued).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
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

            var before = Volatile.Read(ref _resized) ? _before : await WindowSize(cancellationToken).ConfigureAwait(false);   // never this stream's own size
            var resized = await Typed(ResizeArgs(newSize), stdin: null, cancellationToken).ConfigureAwait(false);
            if (resized.IsSuccess)
            {
                (_before, _given) = (before, newSize);
                Volatile.Write(ref _resized, true);
                WakeCapture();
            }

            return resized;
        }
    }
}
