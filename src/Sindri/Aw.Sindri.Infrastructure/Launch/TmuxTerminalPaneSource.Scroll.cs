using System.Globalization;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Wheel and trackpad scrolling on a tmux pane stream (<see cref="TmuxTerminalPaneSource"/>, continued).</summary>
internal sealed partial class TmuxTerminalPaneSource
{
    private sealed partial class PaneStream
    {
        public ValueTask<Result<Unit>> Scroll(int back, CancellationToken cancellationToken)
        {
            lock (_view) { _back = _alt ? 0 : Math.Clamp(back, 0, _hist); }
            WakeCapture();   // capture right away, like a key
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public async ValueTask<Result<Unit>> Wheel(int delta, int col, int row, CancellationToken cancellationToken)
        {
            if (delta == 0 || TryScrollHistory(delta, out var state))
            {
                return Unit.Value;
            }

            if (state.Dead || (!state.Alt && !state.MouseAny))
            {
                return Unit.Value;
            }

            return state.MouseAny
                ? await ForwardMouseWheel(delta, col, row, state, cancellationToken).ConfigureAwait(false)
                : await ForwardWheelKeys(delta, cancellationToken).ConfigureAwait(false);
        }

        internal void Seed(PaneFacts facts)
        {
            lock (_view)
            {
                _alt = facts.Alt;
                _hist = facts.Alt ? 0 : facts.Hist;
                _width = facts.Width;
                _height = facts.Height;
                _dead = facts.Dead;
                _mouseAny = facts.MouseAny;
                _mouseSgr = facts.MouseSgr;
            }
        }

        private bool TryScrollHistory(int delta, out WheelState state)
        {
            lock (_view)
            {
                if (!_alt && _hist > 0)
                {
                    _back = Math.Clamp(_back + delta, 0, _hist);
                    WakeCapture();
                    state = default;
                    return true;
                }

                state = new WheelState(_alt, _dead, _mouseAny, _mouseSgr, _width, _height);
                return false;
            }
        }

        private async ValueTask<Result<Unit>> ForwardMouseWheel(int delta, int col, int row, WheelState state, CancellationToken cancellationToken)
        {
            var c = col > 0 ? Math.Clamp(col, 1, Math.Max(1, state.Width)) : Math.Max(1, state.Width / 2);
            var r = row > 0 ? Math.Clamp(row, 1, Math.Max(1, state.Height)) : Math.Max(1, state.Height / 2);
            var ticks = Math.Clamp((Math.Abs(delta) + 2) / 3, 1, 5);
            var payload = EncodeMouseWheel(up: delta > 0, c, r, ticks, state.MouseSgr);
            var sent = await Typed(TmuxControlCommand.WhileLive(TmuxControlCommand.Type(target.Pane, payload)[0]), stdin: null, cancellationToken).ConfigureAwait(false);
            if (sent.IsSuccess)
            {
                WakeCapture();
            }

            return sent;
        }

        private async ValueTask<Result<Unit>> ForwardWheelKeys(int delta, CancellationToken cancellationToken)
        {
            var key = delta > 0 ? "Up" : "Down";
            var steps = Math.Clamp(Math.Abs(delta), 1, 5);
            Result<Unit> last = Unit.Value;
            for (var i = 0; i < steps; i++)
            {
                last = await Typed(TmuxControlCommand.WhileLive(["send-keys", "-t", target.Pane, key]), stdin: null, cancellationToken).ConfigureAwait(false);
                if (last.IsError)
                {
                    return last;
                }

                WakeCapture();
            }

            return last;
        }

        private static string EncodeMouseWheel(bool up, int col, int row, int ticks, bool sgr)
        {
            var button = up ? 64 : 65;
            var single = sgr
                ? string.Create(CultureInfo.InvariantCulture, $"\u001b[<{button};{col};{row}M")
                : string.Concat("\u001b[M", (char)(32 + button), (char)(32 + Math.Clamp(col, 1, 95)), (char)(32 + Math.Clamp(row, 1, 95)));
            if (ticks <= 1)
            {
                return single;
            }

            var sb = new StringBuilder(single.Length * ticks);
            for (var i = 0; i < ticks; i++)
            {
                _ = sb.Append(single);
            }

            return sb.ToString();
        }
    }

    private readonly record struct WheelState(bool Alt, bool Dead, bool MouseAny, bool MouseSgr, int Width, int Height);
}
