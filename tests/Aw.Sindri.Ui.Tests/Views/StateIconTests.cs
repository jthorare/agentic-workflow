using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.Views.Icons;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>#5151: an icon with nothing to draw takes no room, and its panel no spacing for it.</summary>
[Lane(TestLane.Integration)]
public sealed class StateIconTests
{
    private static Task<T> OnUi<T>(Func<T> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(StateIconTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    // the icon in a row with a word after it, as most call sites have it
    private static (Window Window, TextBlock Word) Row(StateIcon icon)
    {
        var word = new TextBlock { Text = "word" };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, word } };
        var window = new Window { Content = row, Width = 200, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, word);
    }

    [Fact]
    public async Task An_icon_with_no_glyph_takes_no_room()
    {
        var (size, wordAt) = await OnUi(static () =>
        {
            var icon = new StateIcon();
            var (window, word) = Row(icon);
            var seen = (icon.DesiredSize, word.Bounds.X);
            window.Close();
            return seen;
        });

        Assert.Equal((new Size(0, 0), 0d), (size, wordAt));
    }

    [Fact]
    public async Task An_icon_shows_once_it_has_a_glyph_and_a_caller_can_still_hide_it()
    {
        var (before, with, hidden) = await OnUi(static () =>
        {
            var icon = new StateIcon();
            var (window, _) = Row(icon);
            var first = icon.IsVisible;
            icon.Glyph = StateGlyph.Ok;
            var second = icon.IsVisible;
            icon.IsVisible = false;
            icon.Glyph = StateGlyph.Down;
            var third = icon.IsVisible;
            window.Close();
            return (first, second, third);
        });

        Assert.Equal((false, true, false), (before, with, hidden));
    }
}
