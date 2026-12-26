using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// #6787: a pressed button draws itself smaller over a short transition. These tests take the transition away, so the pressed
/// picture is there at once: what a slow machine sees.
/// </summary>
[Trait("Lane", "integration")]
public sealed class PressClicksTests
{
    [Fact]
    public Task A_wide_button_that_draws_itself_smaller_stays_under_the_finger() => OnUi(static (window, button) =>
        PressClicks.Assert(window, button, Middle(window, button)));

    [Fact]
    public Task A_button_that_moves_under_the_finger_fails_the_check() => OnUi(static (window, button) =>
    {
        button.AddHandler(InputElement.PointerPressedEvent, (_, _) => button.Margin = new Thickness(0, 12, 0, 0), handledEventsToo: true);

        _ = Assert.ThrowsAny<Xunit.Sdk.TrueException>(() => PressClicks.Assert(window, button, Middle(window, button)));
    });

    [Fact]
    public Task A_button_that_shrinks_far_under_the_finger_fails_the_check() => OnUi(static (window, button) =>
    {
        button.AddHandler(InputElement.PointerPressedEvent, (_, _) => button.RenderTransform = new ScaleTransform(0.6, 0.6), handledEventsToo: true);

        _ = Assert.ThrowsAny<Xunit.Sdk.TrueException>(() => PressClicks.Assert(window, button, Middle(window, button)));
    });

    private static Point Middle(Window window, Button button) => button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

    private static Task OnUi(Action<Window, Button> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PressClicksTests).Assembly).Dispatch(
        () =>
        {
            var button = new Button { Width = 280, Height = 79, Content = "Press", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Transitions = null };
            var window = new Window { Width = 381, Height = 678, Content = button };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            body(window, button);
            window.Close();
        },
        TestContext.Current.CancellationToken);
}
