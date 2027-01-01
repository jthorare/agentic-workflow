using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The phone's view around a page, and a list that is left rolling.</summary>
public sealed partial class StopRollTests
{
    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(StopRollTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    private static Task<bool> OnUiAsync(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(StopRollTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    // two lists of forty buttons side by side: the open phone's list and detail
    private static Phone Lists(double width)
    {
        static ScrollViewer List(string name)
        {
            var rows = new StackPanel();
            rows.Children.AddRange(Enumerable.Range(0, 40).Select(i => new Button { Content = string.Create(CultureInfo.InvariantCulture, $"{name} {i}"), Height = 60 }));
            return new ScrollViewer { Content = rows };
        }

        var (left, right) = (List("left"), List("right"));
        Grid.SetColumn(right, 1);
        return new Phone(new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Children = { left, right } }, width, 600);
    }

    private sealed class Frozen : IDisposable
    {
        private readonly TimeProvider _real = CoastGuard.Clock;

        internal Frozen()
        {
            CoastGuard.Clock = Time;
        }

        internal FakeTimeProvider Time { get; } = new();

        public void Dispose() => CoastGuard.Clock = _real;
    }

    private sealed class Phone : IDisposable
    {
        internal Phone(object page, double width, double height)
        {
            View.Slot.Content = page;
            Window = new Window { Width = width, Height = height, Content = View };
            Window.Show();
            View.AddHandler(Avalonia.Controls.Button.ClickEvent, (_, _) => Clicks++, handledEventsToo: true);
            Fingers.Draw(Window);
        }

        internal PhoneView View { get; } = new();

        internal Window Window { get; }

        internal int Clicks { get; private set; }

        internal Button Button(string content) => Window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, content));

        internal static ScrollContentPresenter Roller(Control inside) => inside.FindAncestorOfType<ScrollContentPresenter>()!;

        internal void Touch(Control target) => TouchAt(Fingers.Middle(Window, target));

        internal void TouchAt(Point spot)
        {
            var finger = Window.TouchBegin(spot);
            Dispatcher.UIThread.RunJobs();
            Window.TouchEnd(finger, spot);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => Window.Close();
    }

    // why: the speed at the lift comes from the finger's own move times, so no machine's clock decides it
    private sealed class Coast : IDisposable
    {
        private readonly TimedFinger _finger = new();
        private readonly Control _list;

        // why: the age of a coast decides whether it still counts as rolling, and a slow machine must not decide that
        private readonly Frozen _clock = new();

        internal Coast(Control list, double step = -8, int moves = 10, bool sideways = false, double drift = 0, bool drawn = true)
        {
            _list = list;
            (_finger.CanHorizontallyScroll, _finger.CanVerticallyScroll) = (sideways || drift != 0, !sideways);
            var coasting = false;
            list.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasting = true, handledEventsToo: true);
            list.GestureRecognizers.Add(_finger);
            // Avalonia drops the velocity if the host stalls for 40 ms before release, even with timed moves.
            for (var attempt = 0; !coasting && attempt < 3; attempt++)
            {
                _finger.Drag(list, Enumerable.Range(1, moves).Select(i => sideways ? new Point(i * step, 0) : new Point(i * drift, i * step)));
            }

            list.AddHandler(InputElement.ScrollGestureEndedEvent, (_, _) => Ended++, handledEventsToo: true);
            Assert.True(coasting, "the list was not left rolling");
            if (drawn)
            {
                Fingers.Draw((Window)TopLevel.GetTopLevel(list)!);
            }
        }

        internal int Ended { get; private set; }

        internal void Age(TimeSpan by) => _clock.Time.Advance(by);

        // a press ends a coast that still runs
        public void Dispose()
        {
            _finger.Drag(_list, []);
            _clock.Dispose();
        }
    }
}
