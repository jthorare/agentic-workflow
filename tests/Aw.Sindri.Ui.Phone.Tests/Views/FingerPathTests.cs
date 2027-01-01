using Avalonia;
using Aw.Sindri.Ui.Phone.Layout;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Which coast goes against the finger (#6900).</summary>
[Trait("Lane", "unit")]
public sealed class FingerPathTests
{
    [Fact]
    public void A_coast_the_way_the_finger_went_is_kept() => Assert.False(After((0, 40), (0, 40)).Against(new Vector(0, 900), across: true, down: true));

    [Fact]
    public void A_coast_back_from_where_the_finger_went_is_against_it() => Assert.True(After((0, 40), (0, 40), (0, 1)).Against(new Vector(0, -571), across: true, down: true));

    [Fact]
    public void A_twitch_at_the_lift_is_not_a_turn()
    {
        var path = After((0, 80), (0, -2), (0, -2));

        Assert.False(path.Against(new Vector(0, 900), across: true, down: true));
        Assert.True(path.Against(new Vector(0, -900), across: true, down: true));
    }

    [Fact]
    public void A_finger_that_turned_is_followed_by_its_new_way()
    {
        var path = After((0, 200), (0, -3), (0, -3));

        Assert.False(path.Against(new Vector(0, -900), across: true, down: true));
        Assert.True(path.Against(new Vector(0, 900), across: true, down: true));
    }

    [Theory]
    [InlineData(80, 9, 900, -40, false)]
    [InlineData(80, 9, -900, 40, true)]
    [InlineData(9, 80, -40, 900, false)]
    [InlineData(9, 80, 40, -900, true)]
    public void The_axis_the_finger_travelled_farther_along_decides(double x, double y, double coastX, double coastY, bool against) =>
        Assert.Equal(against, After((x, y)).Against(new Vector(coastX, coastY), across: true, down: true));

    [Fact]
    public void A_finger_that_hardly_moved_has_no_way_to_go_against() => Assert.False(After((0, 2)).Against(new Vector(0, -900), across: true, down: true));

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    public void An_axis_the_page_does_not_scroll_along_has_no_say(bool across, bool down, bool against) =>
        Assert.Equal(against, After((80, 9)).Against(new Vector(-900, 40), across, down));

    [Fact]
    public void The_start_distance_alone_is_no_way() => Assert.False(After((-5, 4)).Against(new Vector(900, -40), across: true, down: true));

    private static FingerPath After(params (double X, double Y)[] moves)
    {
        var path = new FingerPath();
        foreach (var (x, y) in moves)
        {
            path.Moved(new Vector(x, y));
        }

        return path;
    }
}
