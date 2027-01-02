using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>"Type" and "Fit to phone" stand on the row of the session's name, on the Wall, a card's terminal and the Mate tab.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallNameRowTests
{
    [Theory]
    [InlineData(381, 1)]
    [InlineData(381, 1.5)]
    [InlineData(866, 1)]
    [InlineData(866, 1.5)]
    public Task Type_and_Fit_stand_beside_the_session_s_name_on_the_wall(int width, double text) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(40, width);
        FrameFile.Save(wall.Window, string.Create(CultureInfo.InvariantCulture, $"phone-name-row-wall-{width}-{text * 10}"));

        var names = Names(wall, two: width > 700);
        Assert.Equal(width > 700 ? 2 : 1, names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var name = wall.Area(names[i]);
            Assert.True(name.Width >= 80, string.Create(CultureInfo.InvariantCulture, $"the name has {name.Width}"));
            var chat = Assert.Single(wall.Buttons("Chat with " + names[i].Text));
            foreach (var (called, control) in ((string, Button)[])[("Chat", chat), ("Type", wall.Buttons("Type")[i]), ("Fit to phone", wall.Buttons("Fit to phone")[i])])
            {
                var button = wall.Area(control);
                Assert.InRange(button.Center.Y, name.Center.Y - 6, name.Center.Y + 6);
                Assert.True(button is { Width: >= 44, Height: >= 44 } && button.Right <= width + 0.5 && button.Left >= name.Right, $"{called} is {button}, the name {name}");
                Assert.All(control.GetVisualDescendants().OfType<TextBlock>().Where(static w => w.IsEffectivelyVisible && w.Opacity > 0),
                    static w => Assert.True(w.TextLayout.Width <= w.Bounds.Width + 0.5, $"{w.Text} is cut"));
            }
        }
    });

    // two panes have rows with their names; a lone one is named by its lit pill
    private static List<TextBlock> Names(WallScreen wall, bool two) =>
    [
        .. wall.Window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.FontWeight == FontWeight.SemiBold && t.Text?.StartsWith("the sample", StringComparison.Ordinal) == true
                && (t.FindAncestorOfType<Button>() is { } pill ? !two && pill.Classes.Contains("primary") : two)),
    ];

    // why: the Mate's name row holds the computer and the way back on the closed phone, so these two stand right under it there
    private static void AssertTools(Window window, Rect row, double width, bool isMate)
    {
        var isUnder = isMate && width < 700;
        foreach (var called in (string[])["Type", "Fit to phone"])
        {
            var button = Area(Assert.Single(Shown(window, called)), window);
            var middle = button.Center.Y - (isUnder ? button.Height : 0);
            Assert.InRange(middle, row.Center.Y - 6, row.Center.Y + 6);
            Assert.True(button is { Width: >= 44, Height: >= 44 } && button.Right <= width, $"{called} is {button}, the name {row}");
            Assert.True(isUnder || button.Left >= row.Right - 0.5, $"{called} is {button}, the name {row}");
        }
    }

    // why: a fixture's title and the buttons must be one row, under or beside nothing else, and the way back stays
    [Theory]
    [InlineData("8d-card-terminal", "Retry the order export when the bucket is slow", 381, 1)]
    [InlineData("8d-card-terminal", "Retry the order export when the bucket is slow", 381, 1.5)]
    [InlineData("8d-card-terminal", "Retry the order export when the bucket is slow", 866, 1.5)]
    [InlineData("9c-mate-terminal", "Mate", 381, 1)]
    [InlineData("9c-mate-terminal", "Mate", 381, 1.5)]
    [InlineData("9c-mate-terminal", "Mate", 866, 1.5)]
    public Task Type_and_Fit_stand_on_the_page_s_name_row(string fixture, string title, int width, double text) => WallScreen.OnUi(text, async () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        for (var i = 0; i < 500 && Shown(window, "Type").Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-name-row-{fixture}-{width}-{text * 10}"));
        var name = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title") && string.Equals(t.Text, title, StringComparison.Ordinal));
        var row = Area(name, window);
        AssertTools(window, row, width, isMate: fixture.StartsWith('9'));

        if (fixture.StartsWith('8'))
        {
            var back = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Back", StringComparison.Ordinal));
            Assert.InRange(Area(back, window).Center.Y, row.Center.Y - 6, row.Center.Y + 6);
        }

        window.Close();
    });

    // why: an empty holder for the buttons must take no room, or the title leaves the middle
    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task A_title_without_buttons_stands_in_the_middle(int width) => WallScreen.OnUi(1, () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("6-home");
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title"));
        Assert.InRange(Area(title, window).Center.X, (width / 2d) - 0.5, (width / 2d) + 0.5);
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task The_mate_s_buttons_come_back_when_its_terminal_opens_again(int width) => WallScreen.OnUi(1, async () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("9c-mate-terminal");
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        static async Task Until(Func<bool> seen)
        {
            for (var i = 0; i < 500 && !seen(); i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(2, TestContext.Current.CancellationToken);
            }

            Assert.True(seen(), "it never showed");
        }

        await Until(() => Shown(window, "Type").Count == 1);
        foreach (var label in (string[])[width > 700 ? "Hide terminal" : "Chat", "Terminal"])
        {
            var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && string.Equals(b.Content as string, label, StringComparison.Ordinal));
            button.Command!.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            if (string.Equals(label, "Terminal", StringComparison.Ordinal))
            {
                await Until(() => Shown(window, "Type") is [{ IsEffectivelyEnabled: true }] && Shown(window, "Fit to phone").Count == 1);
            }
            else
            {
                Assert.Empty(Shown(window, "Type"));
                Assert.Empty(Shown(window, "Fit to phone"));
            }
        }

        window.Close();
    });

    // The closed phone with the keyboard up, which covers 270 of its 678: what is left for the terminal.
    [Theory]
    [InlineData(1, 160)]
    [InlineData(1.5, 160)]
    public Task The_keyboard_leaves_the_terminal_its_lines_on_the_closed_phone(double text, int least) => WallScreen.OnUi(text, async () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("8-live-wall");
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        for (var i = 0; i < 500 && Shown(window, "Type").Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        view.Fit(default, 270);
        _ = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single(static p => p.IsEffectivelyVisible);
        var seen = pane.FindAncestorOfType<ScrollViewer>()!.Viewport.Height;
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-name-row-keyboard-{text * 10}"));
        // why: the headless session always gives a test its output
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"text {text}: {seen} points, {Math.Floor((seen - 7) / pane.CellSize.Height)} lines of {pane.CellSize.Height} at size {pane.TerminalFontSize}"));
        Assert.True(seen >= least, string.Create(CultureInfo.InvariantCulture, $"{seen} points are left for the terminal, {Math.Floor((seen - 7) / pane.CellSize.Height)} lines of {pane.CellSize.Height}"));
        window.Close();
    });

    private static List<Button> Shown(Window window, string name) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal))];

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);
}
