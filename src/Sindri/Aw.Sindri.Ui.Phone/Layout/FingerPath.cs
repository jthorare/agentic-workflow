using Avalonia;

namespace Aw.Sindri.Ui.Phone.Layout;

/// <summary>Which way a finger went last in one drag. The deltas and the coast count the same way: the way the page moves.</summary>
internal sealed class FingerPath
{
    private readonly Axis _x = new();
    private readonly Axis _y = new();

    /// <summary>Takes one move of the drag.</summary>
    internal void Moved(Vector delta)
    {
        _x.Moved(delta.X);
        _y.Moved(delta.Y);
    }

    /// <summary>
    /// Whether a coast at this speed goes back against the finger. Only an axis the page scrolls along is judged; with both, the one the
    /// finger travelled farther along decides.
    /// </summary>
    internal bool Against(Vector coast, bool across, bool down) =>
        across && (!down || _x.Travel > _y.Travel) ? _x.Against(coast.X) : down && _y.Against(coast.Y);

    private sealed class Axis
    {
        // A finger twitches as it lifts: it has turned only when it is this far back from the farthest it got. It is also the recognizer's
        // start distance, which it reports on an axis the finger never moved along: that alone is no way.
        private const double Turn = 5;

        private double _at;
        private double _farthest;
        private int _way;

        internal double Travel { get; private set; }

        internal void Moved(double delta)
        {
            _at += delta;
            Travel += Math.Abs(delta);
            var onward = (_at - _farthest) * _way;
            if (_way == 0 ? Math.Abs(_at) > Turn : onward < -Turn)
            {
                (_way, _farthest) = (Math.Sign(_at - _farthest), _at);
            }
            else if (onward > 0)
            {
                _farthest = _at;
            }
        }

        internal bool Against(double coast) => coast * _way < 0;
    }
}
