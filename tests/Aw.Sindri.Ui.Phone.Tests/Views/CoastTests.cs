using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A page never rolls against the finger that left it (#6900).</summary>
[Trait("Lane", "unit")]
public sealed class CoastTests
{
    // ten quick moves up, then four that almost stand: Avalonia 12.1.4 makes of them a coast downwards
    [Fact]
    public Task A_hard_brake_leaves_the_page_where_the_finger_left_it() => Lifted(
        Ys([.. Enumerable.Repeat(-16d, 10), .. Enumerable.Repeat(-0.8, 4)]),
        static (lifted, later, ended) =>
        {
            Assert.Equal(lifted, later);
            Assert.Equal(1, ended);
        });

    [Fact]
    public Task A_quick_swipe_still_rolls_on() => Lifted(
        Ys([.. Enumerable.Repeat(-16d, 14)]),
        static (lifted, later, _) => Assert.True(later > lifted, $"lifted at {lifted}, rolled to {later}"));

    [Fact]
    public Task A_finger_that_turned_round_is_followed_the_new_way() => Lifted(
        Ys([.. Enumerable.Repeat(-16d, 10), .. Enumerable.Repeat(16d, 8)]),
        static (lifted, later, _) => Assert.True(later < lifted, $"lifted at {lifted}, rolled to {later}"));

    private static IReadOnlyList<double> Ys(IReadOnlyList<double> steps)
    {
        var y = 0d;
        return [.. steps.Select(step => y += step)];
    }

    // the offset at the lift, the offset once the coast has moved it or ended, and how often the gesture ended
    private static Task Lifted(IReadOnlyList<double> ys, Action<double, double, int> check) => HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(CoastTests).Assembly)
        .Dispatch(
            async () =>
            {
                var page = new Border { Height = 4000 };
                var scroller = new ScrollViewer { Content = page };
                var window = new Window { Width = 381, Height = 600, Content = scroller };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var (coasting, ended) = (false, 0);
                page.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasting = true, handledEventsToo: true);
                page.AddHandler(InputElement.ScrollGestureEndedEvent, (_, _) => ended++, handledEventsToo: true);
                var finger = new TimedFinger();
                page.GestureRecognizers.Add(finger);

                // why: Avalonia gives no coast when 40 ms of real time pass between the last move and the lift: such a drag is made again
                for (var attempt = 0; !coasting && attempt < 50; attempt++)
                {
                    scroller.Offset = new Vector(0, 2000);
                    ended = 0;
                    Dispatcher.UIThread.RunJobs();
                    finger.Drag(page, ys);
                }

                Assert.True(coasting, "no drag of 50 coasted");
                var lifted = scroller.Offset.Y;

                // the count only ends a hang
                for (var frame = 0; ended == 0 && scroller.Offset.Y == lifted && frame < 5000; frame++)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(1, TestContext.Current.CancellationToken);
                }

                check(lifted, scroller.Offset.Y, ended);
                finger.Drag(page, []);
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);
}
