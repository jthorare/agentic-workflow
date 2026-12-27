using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What the Mac's look at the Duo found (issues 5883 and 5935), with the Duo's column on the right and its home bar.</summary>
[Trait("Lane", "integration")]
public sealed class DesignFindingsTests
{
    private const double Column = 85;
    private const double HomeBar = 34;

    [Theory]
    [InlineData("6-home", 466, 678)]
    [InlineData("4c-home-lost", 466, 678)]
    [InlineData("6-home", 951, 669)]
    public Task The_bars_reach_the_screen_edges_and_their_buttons_stay_clear(string name, int width, int height) => OnUi(() =>
    {
        var (window, view) = Open(name, width, height);
        view.Fit(new Thickness(0, 0, Column, HomeBar), 0);
        Dispatcher.UIThread.RunJobs();

        var bars = window.GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && (b.Classes.Contains("tab-bar") || b.Classes.Contains("banner"))).ToList();
        Assert.Equal(string.Equals(name, "6-home", StringComparison.Ordinal) ? 1 : 2, bars.Count);
        foreach (var bar in bars)
        {
            Assert.Equal(width, bar.TranslatePoint(new Point(bar.Bounds.Width, 0), window)!.Value.X, 1.0);
            if (bar.Classes.Contains("tab-bar"))
            {
                Assert.Equal(height, bar.TranslatePoint(new Point(0, bar.Bounds.Height), window)!.Value.Y, 1.0);
            }

            foreach (var button in bar.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible))
            {
                var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window)!.Value;
                Assert.True(corner.X <= width - Column + 1 && corner.Y <= height - HomeBar + 1, $"a button reaches {corner}");
            }
        }

        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"findings-{name}-{width}"));
        AssertPaintedToTheEdges(window, bars);
        window.Close();
    });

    [Theory]
    [InlineData("10b-usage-unseen", "nothing is wrong", 381, 678)]
    [InlineData("10b-usage-unseen", "nothing is wrong", 866, 669)]
    [InlineData("10c-usage-unread", "says more", 381, 678)]
    [InlineData("10c-usage-unread", "says more", 866, 669)]
    public Task A_computer_whose_usage_is_unseen_says_what_that_means(string name, string words, int width, int height) => OnUi(() =>
    {
        var (window, _) = Open(name, width, height);

        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text?.Contains(words, StringComparison.Ordinal) == true);
        window.Close();
    });

    [Theory]
    [InlineData("9m-mate-start", "Start", false)]
    [InlineData("9b-mate-restart", "Restart", true)]
    public Task Only_the_yes_that_stops_something_is_red(string name, string words, bool red) => OnUi(() =>
    {
        var (window, _) = Open(name, 381, 678);

        var yes = window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && words.Equals(b.Content) && b.Classes.Contains("small"));

        Assert.Equal(red, yes.Classes.Contains("danger"));
        window.Close();
    });

    [Theory]
    [InlineData("2-add-computer")]
    [InlineData("2c-edit-computer")]
    public Task A_form_waits_for_a_tap_before_it_opens_the_keyboard(string name) => OnUi(() =>
    {
        var (window, _) = Open(name, 381, 678);
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsFocused);
        window.Close();
    });

    [Fact]
    public Task The_wall_pills_start_where_the_computer_pill_does() => OnUi(() =>
    {
        var (window, _) = Open("8-live-wall", 381, 678);

        var pills = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("pill"))
            .Select(b => b.TranslatePoint(default, window)!.Value).OrderBy(static p => p.Y).ToList();

        Assert.True(pills.Count >= 2, "the computer's pill and the sessions'");
        Assert.Equal(pills[0].X, pills[1].X, 1.0);
        window.Close();
    });

    // without the keyboard opening by itself, a tap on a field still brings it up over the form
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task The_add_button_can_be_scrolled_to_above_the_keyboard(int width, int height) => OnUi(() =>
    {
        var (window, view) = Open("2-add-computer", width, height);
        var keyboard = height * 0.4;
        view.Fit(default, keyboard);
        Dispatcher.UIThread.RunJobs();
        var add = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && b.Classes.Contains("primary"));

        add.BringIntoView();
        Dispatcher.UIThread.RunJobs();

        var bottom = add.TranslatePoint(new Point(0, add.Bounds.Height), window)!.Value.Y;
        Assert.True(bottom <= height - keyboard + 1, string.Create(CultureInfo.InvariantCulture, $"the button ends at {bottom}, the keyboard starts at {height - keyboard}"));
        window.Close();
    });

    private static void AssertPaintedToTheEdges(Window window, List<Border> bars)
    {
        // why: the boxes alone don't say what is painted; an ancestor that clips cuts the colour off at the safe area
        foreach (var bar in bars)
        {
            foreach (var above in bar.GetVisualAncestors().OfType<Control>().Where(static a => a.ClipToBounds))
            {
                var corner = bar.TranslatePoint(new Point(bar.Bounds.Width, bar.Bounds.Height), above)!.Value;
                Assert.True(corner.X <= above.Bounds.Width + 1 && corner.Y <= above.Bounds.Height + 1, $"{above.GetType().Name} cuts the bar's colour off at {above.Bounds}");
            }
        }

        // only a run that draws (AW_UI_FRAMES=1) has pixels to read
        using var frame = window.CaptureRenderedFrame();
        if (frame is null)
        {
            return;
        }

        var width = (int)window.Width;
        var height = (int)window.Height;
        using var pixels = frame.Lock();
        int At(int x, int y) => Marshal.ReadInt32(pixels.Address, (y * pixels.RowBytes) + (x * 4));
        foreach (var bar in bars)
        {
            var row = (int)bar.TranslatePoint(default, window)!.Value.Y + 4;
            var path = string.Join(" < ", bar.GetVisualAncestors().Select(static a => $"{a.GetType().Name}(clips={a.ClipToBounds}, {a.Bounds})"));
            Assert.True(At(2, row) == At(width - 3, row), $"the bar's colour stops before the right edge; {path}");
            if (bar.Classes.Contains("tab-bar"))
            {
                Assert.True(At(2, row) == At(2, height - 3), $"the tab bar's colour stops before the bottom edge; {path}");
            }
        }
    }

    private static (Window Window, PhoneView View) Open(string name, int width, int height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DesignFindingsTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
