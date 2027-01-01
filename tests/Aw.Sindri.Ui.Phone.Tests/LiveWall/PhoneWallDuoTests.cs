using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The Wall and a terminal page in the whole app on the iPhone Duo, with the room that iOS keeps for itself taken off.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallDuoTests
{
    // the status column on the right and the home bar, as the simulator says them
    private static readonly Thickness _kept = new(0, 0, 85, 34);

    [Fact]
    public Task The_closed_phone_gives_the_walls_terminal_450_points_under_two_rows() => WallScreen.OnUi(1, async () =>
    {
        var window = await Open("8-live-wall", 466, 678);

        var screen = Terminal(window);
        Assert.True(screen.Height >= 450, string.Create(CultureInfo.InvariantCulture, $"the terminal is {screen.Height} high, from {screen.Top}"));
        var rows = Buttons(window).Where(b => Area(b, window).Bottom <= screen.Top + 0.5).Select(b => (int)Area(b, window).Center.Y).Distinct().Count();
        Assert.Equal(2, rows);
        _ = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "api", StringComparison.Ordinal));
        var (plus, more) = (Area(Button(window, "Start an agent"), window), Area(window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "More", StringComparison.Ordinal)), window));
        Assert.Equal((more.Left, more.Right), (plus.Left, plus.Right));
        FrameFile.Save(window, "phone-duo-wall-closed");
        window.Close();
    });

    [Theory]
    [InlineData("8-live-wall", 466, 678)]
    [InlineData("8-live-wall", 951, 669)]
    [InlineData("8d-card-terminal", 466, 678)]
    [InlineData("8d-card-terminal", 951, 669)]
    public Task Paste_stands_apart_and_every_button_keeps_44_points_off_the_edges(string fixture, int width, int height) => WallScreen.OnUi(1, async () =>
    {
        var window = await Open(fixture, width, height);

        var (right, paste) = (Area(Button(window, "Right"), window), Area(Button(window, "Paste"), window));
        Assert.True(paste.Left - right.Right >= 8, string.Create(CultureInfo.InvariantCulture, $"Paste starts {paste.Left - right.Right} after the arrow"));
        Assert.All(Buttons(window).Where(static b => !b.Classes.Contains("tab")), b =>
        {
            var area = Area(b, window);
            Assert.True(area is { Width: >= 44, Height: >= 44 } && area.Left >= 4 && area.Right <= width - _kept.Right, $"{AutomationProperties.GetName(b)} is {area}");
        });
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-duo-{fixture}-{width}"));
        window.Close();
    });

    // why: the row reaches over its page's top edge, where a parent that clips would cut it and keep a finger off it
    [Fact]
    public Task The_sessions_row_is_whole_and_its_words_stand_in_the_middle_of_its_buttons() => WallScreen.OnUi(1, async () =>
    {
        var window = await Open("8-live-wall", 466, 678);

        foreach (var name in (string[])["api, Running, selected", "Chat with api", "Type", "Fit to phone", "Start an agent"])
        {
            var button = Button(window, name);
            var area = Area(button, window);
            var hit = window.InputHitTest(new Point(area.Left + 20, area.Top + 1)) as Visual;
            Assert.True(hit is not null && (ReferenceEquals(hit, button) || button.IsVisualAncestorOf(hit)), $"{name} is cut at the top: {hit}");
            foreach (var words in button.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Opacity > 0))
            {
                Assert.InRange(Area(words, window).Center.Y - area.Center.Y, -1, 1);
            }
        }

        window.Close();
    });

    // why: Fluent painted a switch that is off grey, so Ctrl looked pressed and "Fit" unlike "Type"
    [Fact]
    public Task A_switch_that_is_off_looks_like_the_button_beside_it_and_one_that_is_on_does_not() => WallScreen.OnUi(1, async () =>
    {
        var window = await Open("8d-card-terminal", 466, 678);

        var (ctrl, esc) = (Button(window, "Ctrl"), Button(window, "Esc"));
        Assert.Equal(Look(esc), Look(ctrl));
        Assert.NotEqual(Look(Button(window, "Type")), Look(Button(window, "Fit to phone")));   // it is on as the page opens
        ((Avalonia.Controls.Primitives.ToggleButton)ctrl).IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(Look(esc), Look(ctrl));
        window.Close();
    });

    [Fact]
    public Task Switching_back_to_a_session_shows_its_last_picture_in_the_same_pass_over_the_same_link() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var first = Assert.Single(wall.Panes());
        Pick(wall, "b");
        await wall.Settle();
        Assert.NotSame(first, Assert.Single(wall.Panes()));
        wall.Computers["a"].Sent.Clear();

        for (var i = 0; i < 5; i++)
        {
            var since = Stopwatch.GetTimestamp();
            Pick(wall, "a");   // nothing is awaited: no link could have answered
            var took = Stopwatch.GetElapsedTime(since);

            var pane = Assert.Single(wall.Panes());
            Assert.Same(first, pane);
            Assert.False(pane.Dimmed);
            Assert.True(pane.Bounds is { Width: > 50, Height: > 5 }, $"{pane.Bounds}");
            TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"switch {i}: {took.TotalMilliseconds:0.0} ms"));
            Pick(wall, "b");
        }

        Assert.All(wall.Computers.Values, static c => Assert.Single(c.Opened));
    });

    private static void Pick(WallScreen wall, string session)
    {
        var pill = wall.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("pill") && AutomationProperties.GetName(b)!.Contains("session " + session, StringComparison.Ordinal));
        pill.Command!.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
    }

    private static (object? Ground, object? Edge, CornerRadius Corner) Look(Button button)
    {
        var drawn = button.GetVisualDescendants().OfType<ContentPresenter>().First();
        return (drawn.Background, drawn.BorderBrush, drawn.CornerRadius);
    }

    private static async Task<Window> Open(string fixture, int width, int height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        view.Fit(_kept, 0);
        for (var i = 0; i < 500 && !window.GetVisualDescendants().OfType<Button>().Any(static b => b.IsEffectivelyEnabled && string.Equals(AutomationProperties.GetName(b), "Paste", StringComparison.Ordinal)); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<Button> Buttons(Window window) => [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.TemplatedParent is null)];

    private static Button Button(Window window, string name) => Buttons(window).First(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    // the terminal's own ground
    private static Rect Terminal(Window window)
    {
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().First(static p => p.IsEffectivelyVisible);
        return Area(pane.FindAncestorOfType<ScrollViewer>()!.FindAncestorOfType<Panel>()!, window);
    }

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);
}
