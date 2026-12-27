using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A page never rolls against the finger that left it (#6900).</summary>
[Trait("Lane", "unit")]
public sealed class CoastTests
{
    // ten quick moves up, then four that almost stand: Avalonia 12.1.4 makes of them a coast downwards
    private static readonly double[] _brake = [.. Enumerable.Repeat(-16d, 10), .. Enumerable.Repeat(-0.8, 4)];

    [Fact]
    public Task A_hard_brake_leaves_the_page_where_the_finger_left_it() => Lifted(Moves(_brake), Stays);

    [Fact]
    public Task A_quick_swipe_still_rolls_on() => Lifted(Moves(Enumerable.Repeat(-16d, 14)), RollsOn);

    [Fact]
    public Task A_finger_that_turned_round_is_followed_the_new_way() => Lifted(
        Moves([.. Enumerable.Repeat(-16d, 10), .. Enumerable.Repeat(16d, 8)]),
        static (lifted, later, _) => Assert.True(later < lifted, Told(lifted, later)));

    // a page that scrolls up and down only: what the finger does sideways has no say
    [Fact]
    public Task A_small_flick_that_drifts_still_rolls_on() => Lifted(Moves([-3, -3, -3], [0.2, 0.2, 0.2]), RollsOn);

    [Fact]
    public Task A_slanted_swipe_that_brakes_sideways_still_rolls_on() => Lifted(
        Moves(Enumerable.Repeat(-9d, 14), _brake.Select(static step => -step)),
        RollsOn);

    [Fact]
    public Task A_slanted_swipe_that_brakes_upwards_stays() => Lifted(Moves(_brake, Enumerable.Repeat(20d, 14)), Stays);

    [Fact]
    public Task A_scrollers_own_recognizer_says_which_way_it_scrolls() => OnUi(() =>
    {
        var window = new Window { Content = new ScrollViewer { Content = new Border { Height = 4000 } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var presenter = Assert.Single(window.GetVisualDescendants().OfType<ScrollContentPresenter>());
        var own = Assert.Single(presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>());

        Assert.True(own.CanVerticallyScroll);
        Assert.False(own.CanHorizontallyScroll);
        window.Close();
        return Task.CompletedTask;
    });

    private static void Stays(double lifted, double later, int ended)
    {
        Assert.Equal(lifted, later);
        Assert.Equal(1, ended);
    }

    private static void RollsOn(double lifted, double later, int ended) => Assert.True(later > lifted, Told(lifted, later));

    private static string Told(double lifted, double later) => string.Create(CultureInfo.InvariantCulture, $"lifted at {lifted}, rolled to {later}");

    // where the finger is after each step, down and sideways
    private static IReadOnlyList<Point> Moves(IEnumerable<double> down, IEnumerable<double>? across = null)
    {
        var steps = down.ToList();
        var sideways = across?.ToList() ?? [.. steps.Select(static _ => 0d)];
        var at = default(Point);
        return [.. steps.Select((step, i) => at += new Point(sideways[i], step))];
    }

    private static Task<bool> OnUi(Func<Task> test) => HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(CoastTests).Assembly)
        .Dispatch(
            async () =>
            {
                await test();
                return true;
            },
            TestContext.Current.CancellationToken);

    // the offset at the lift, the offset once the coast has moved it or ended, and how often the gesture ended
    private static Task<bool> Lifted(IReadOnlyList<Point> moves, Action<double, double, int> check) => OnUi(async () =>
    {
        using var page = new CoastingPage();
        var lifted = page.Swipe(moves);
        await page.UntilItMovesOrEnds(lifted);
        check(lifted, page.Offset, page.Ended);
    });
}
