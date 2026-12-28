using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>A button whose border warns, red before it removes and amber while it asks, keeps that border under the pointer and while it is pressed (issue 7065).</summary>
[Lane(TestLane.Integration)]
public sealed class WarningBorderTests
{
    [Theory]
    [InlineData("command-control destructive", "Brush.Error", "Brush.Error")]
    [InlineData("bar-button asking", "Brush.Attention", "Brush.Attention")]
    [InlineData("bar-button primary asking", "Brush.Attention", "Brush.Attention")]
    [InlineData("command-control destructive primary", "Brush.ErrorFillHover", "Brush.ErrorFillPressed")]
    public Task The_border_stays_under_the_pointer_and_while_pressed(string classes, string hovered, string pressed) => WithButton(classes, (window, button) =>
    {
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle);
        Settle(window);
        Assert.Equal((true, Token(window, hovered)), (button.IsPointerOver, Border(button)));

        window.MouseDown(middle, MouseButton.Left);
        Settle(window);
        Assert.Equal((true, Token(window, pressed)), (button.IsPressed, Border(button)));
    });

    [Fact]
    public Task A_disabled_destructive_button_has_the_quiet_border() => WithButton("command-control destructive", (window, button) =>
    {
        button.IsEnabled = false;
        Settle(window);
        Assert.Equal(Token(window, "Brush.Hairline"), Border(button));
    });

    private static Color? Token(Window window, string key)
    {
        Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var found));
        return ((ISolidColorBrush)found!).Color;
    }

    private static Color? Border(Button button) =>
        (button.GetVisualDescendants().OfType<ContentPresenter>().First().BorderBrush as ISolidColorBrush)?.Color;

    private static async Task WithButton(string classes, Action<Window, Button> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WarningBorderTests).Assembly).Dispatch(
            () =>
            {
                var button = new Button { Content = "Remove it", Margin = new Thickness(20) };
                button.Classes.AddRange(classes.Split(' '));
                var window = new Window { Content = button, Width = 160, Height = 80 };
                try
                {
                    window.Show();
                    Settle(window);
                    body(window, button);
                }
                finally
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            },
            TestContext.Current.CancellationToken);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
