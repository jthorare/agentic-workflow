using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

[Trait("Lane", "unit")]
public sealed class KeyTimesTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly List<string> _painted = [];
    private readonly List<string> _arrived = [];
    private readonly TerminalLatency _latency;
    private readonly KeyTimes _times;

    public KeyTimesTests()
    {
        _latency = new TerminalLatency(_clock, _painted.Add);
        _times = new KeyTimes(_latency, _clock, _arrived.Add);
    }

    [Fact]
    public void A_key_is_timed_to_its_picture_and_to_its_paint()
    {
        var grid = Grid();

        _times.Typed();
        _clock.Advance(TimeSpan.FromMilliseconds(30));
        _times.Drawn(grid);
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        _latency.Painted(grid, static () => "phone");

        Assert.Equal(["30.0"], _arrived, StringComparer.Ordinal);
        Assert.Equal(["1 phone 50.0"], _painted, StringComparer.Ordinal);
    }

    [Fact]
    public void A_key_pressed_while_one_waits_does_not_start_the_time_again()
    {
        _times.Typed();
        _clock.Advance(TimeSpan.FromMilliseconds(30));
        _times.Typed();
        _clock.Advance(TimeSpan.FromMilliseconds(10));
        _times.Drawn(Grid());

        Assert.Equal(["40.0"], _arrived, StringComparer.Ordinal);
    }

    [Fact]
    public void A_picture_without_a_waiting_key_is_not_timed()
    {
        _times.Drawn(Grid());
        _times.Typed();
        _times.Forget();
        _times.Drawn(Grid());

        Assert.Empty(_arrived);
    }

    [Fact]
    public void A_key_that_got_no_picture_for_five_seconds_is_given_up()
    {
        _times.Typed();
        _clock.Advance(TimeSpan.FromSeconds(5));
        _times.Typed();
        _clock.Advance(TimeSpan.FromMilliseconds(15));
        _times.Drawn(Grid());

        Assert.Equal(["15.0"], _arrived, StringComparer.Ordinal);
    }

    [Fact]
    public void Nothing_is_written_while_the_probe_is_off()
    {
        var times = new KeyTimes(new TerminalLatency(_clock, write: null), _clock, _arrived.Add);

        times.Typed();
        times.Drawn(Grid());

        Assert.Empty(_arrived);
    }

    private static TerminalGrid Grid() => TerminalFrameParser.Parse("$", "1 0 80 1 0 0 0 0");
}
