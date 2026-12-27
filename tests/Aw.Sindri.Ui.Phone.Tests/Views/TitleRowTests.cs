using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The computer's pill stands on the row of the tab's name (issue 5935).</summary>
[Trait("Lane", "integration")]
public sealed class TitleRowTests
{
    // why: the row and the gap under it; with the computer on a row of its own it was 100
    private const double Header = 52;

    public static MatrixTheoryData<string, double, bool> Tabs => new(["Boards", "Needs You", "Wall", "Usage"], [1, 1.5], [false, true]);

    public static MatrixTheoryData<double, bool> Sizes => new([1, 1.5], [false, true]);

    [Theory]
    [MemberData(nameof(Tabs))]
    public Task The_computer_stands_beside_the_tab_s_name(string tab, double text, bool open) => OnUi(text, () =>
    {
        var (window, width, _) = Open("6-home", open);
        Choose(window, tab);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"title-row-{tab}-{(open ? "open" : "closed")}-{text * 10}"));

        var pill = Pill(window);
        var chip = Area(pill, window);
        var title = Area(Title(window), window);
        Assert.InRange(chip.Center.Y - title.Center.Y, -1, 1);
        Assert.True(chip is { Left: >= 16, Height: >= 44, Width: >= 90 } && chip.Right <= title.Left, $"the computer is at {chip}, the name at {title}");
        Assert.True(title.Right <= width - 51.5, $"the name is at {title}");
        Assert.True(Header >= HeaderOf(window) - 0.5, string.Create(CultureInfo.InvariantCulture, $"the header takes {HeaderOf(window)}"));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_finger_on_the_computer_where_it_is_painted_finds_it(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("6-home", open);
        var pill = Pill(window);
        var area = Area(pill, window);
        // why: a hit is found in what was last drawn, and a busy session may not have drawn this window yet
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        foreach (var spot in (Point[])[area.Center, new(area.Left + 24, area.Top + 2), new(area.Right - 24, area.Bottom - 2)])
        {
            var hit = Assert.IsType<Visual>(window.InputHitTest(spot), exactMatch: false);
            Assert.Contains(pill, hit.GetSelfAndVisualAncestors());
        }

        window.Close();
    });

    // why: 28 points of body text over 17 is iOS's accessibility-medium
    [Theory]
    [InlineData(1, false)]
    [InlineData(1.5, false)]
    [InlineData(28d / 17, false)]
    [InlineData(28d / 17, true)]
    public Task The_computer_s_name_is_never_cut_beside_the_tab_s_name(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("6-home", open);
        foreach (var tab in (string[])["Boards", "Needs You", "Wall", "Usage"])
        {
            Choose(window, tab);
            var name = Pill(window).GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.DoesNotContain(name.TextLayout.TextLines, static l => l.HasCollapsed);
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_long_computer_name_goes_under_the_tab_s_name_and_is_cut_only_there(double text, bool open) => OnUi(text, () =>
    {
        var (window, width, _) = Open("6-home", open);
        var pill = Pill(window);
        var name = pill.GetVisualDescendants().OfType<TextBlock>().Single();
        name.Text = string.Concat(Enumerable.Repeat("the-build-computer-under-the-desk-in-the-second-office-by-the-window-", 3));
        Dispatcher.UIThread.RunJobs();

        var chip = Area(pill, window);
        var title = Area(Title(window), window);
        Assert.True(chip.Top >= title.Bottom - 0.5 && chip.Right <= width - 15.5, $"the computer is at {chip}, the name at {title}");
        Assert.Contains(name.TextLayout.TextLines, static l => l.HasCollapsed);
        window.Close();
    });

    // why: the screen's top left corner is round, with a radius of about 55 points
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_round_corner_cuts_nothing_of_the_computer(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("6-home", open);
        ClearOfTheCorner(Area(Pill(window), window));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_round_corner_cuts_nothing_of_a_page_s_Back(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("8d-card-terminal", open);
        var back = Assert.Single(Buttons(window), static b => Named(b, "Back"));
        Assert.Equal(back.Bounds.Height / 2, Math.Min(back.CornerRadius.TopLeft, back.Bounds.Height / 2));
        ClearOfTheCorner(Area(back, window));
        window.Close();
    });

    // why: a second tap, meant for "Terminal" again, must find the way back and never "Type" or the computer
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task What_replaces_Terminal_under_the_finger_is_the_way_back(double text, bool open) => WallScreen.OnUi(text, async () =>
    {
        var (window, _, _) = Open("9-mate", open);
        var terminal = Assert.Single(Buttons(window), static b => b.Content as string is { } words && string.Equals(words, "Terminal", StringComparison.Ordinal));
        var spot = Area(terminal, window).Center;
        var top = HeaderOf(window);

        terminal.Command!.Execute(terminal.CommandParameter);
        var back = open ? "Hide terminal" : "Chat";
        for (var i = 0; i < 500; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var under = Assert.IsType<Visual>(window.InputHitTest(spot), exactMatch: false).GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault();
            Assert.Equal(back, under?.Content as string);
            if (Buttons(window).Any(static b => Named(b, "Type")))
            {
                break;
            }

            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.Contains(Buttons(window), static b => Named(b, "Type"));
        Assert.Equal(top, HeaderOf(window));
        window.Close();
    });

    // why: the banner takes its own height over the tab; nothing else may move
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_computer_moves_only_by_the_banner_while_the_link_comes_back(bool open) => OnUi(1, () =>
    {
        static Rect Spot(string fixture, bool open)
        {
            var (window, _, _) = Open(fixture, open);
            var banner = window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("banner"));
            var spot = Area(Pill(window), window);
            var over = banner.IsVisible ? banner.Bounds.Height : 0;
            window.Close();
            return spot.Translate(new Vector(0, -over));
        }

        Assert.Equal(Spot("6-home", open), Spot("4b-home-reconnecting", open));
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task No_tab_change_moves_the_computer_or_the_page(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("6-home", open);
        Pill(window).GetVisualDescendants().OfType<TextBlock>().Single().Text = "build-mac-1";
        Dispatcher.UIThread.RunJobs();
        var (chip, top) = (Area(Pill(window), window), HeaderOf(window));
        foreach (var tab in (string[])["Needs You", "Wall", "Usage", "Boards"])
        {
            Choose(window, tab);
            Assert.Equal(chip, Area(Pill(window), window));
            Assert.Equal(top, HeaderOf(window));
        }

        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task Folding_and_unfolding_keeps_the_computer_beside_the_name(double text) => OnUi(text, () =>
    {
        var (window, _, view) = Open("6-home", open: true);
        foreach (var open in (bool[])[false, true])
        {
            (window.Width, window.Height) = open ? (866, 669) : (466, 678);
            Dispatcher.UIThread.RunJobs();
            view.Fit(open ? default : new Thickness(0, 0, 85, 0), 0);
            Dispatcher.UIThread.RunJobs();

            var chip = Area(Pill(window), window);
            var title = Area(Title(window), window);
            Assert.InRange(chip.Center.Y - title.Center.Y, -1, 1);
            Assert.True(chip.Right <= title.Left && title.Right <= (open ? 866 : 381), $"the computer is at {chip}, the name at {title}");
        }

        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_screen_reader_meets_the_tab_s_name_before_the_computer(bool open) => OnUi(1, () =>
    {
        var (window, _, _) = Open("6-home", open);
        var order = window.GetVisualDescendants().ToList();
        Assert.True(order.IndexOf(Title(window)) < order.IndexOf(Pill(window)), "the computer comes first");
        window.Close();
    });

    // why: with "Type" and "Fit to phone" in the title's row the computer has a row of its own, whether they show or not
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task With_the_Mate_s_terminal_open_the_computer_stands_under_the_name_and_stays(double text, bool open) => WallScreen.OnUi(text, async () =>
    {
        var (window, _, view) = Open("9c-mate-terminal", open);
        for (var i = 0; i < 500 && !Buttons(window).Any(static b => Named(b, "Type")); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(Area(Pill(window), window).Top >= Area(Title(window), window).Bottom - 0.5, $"the computer is at {Area(Pill(window), window)}");
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"title-row-mate-terminal-{(open ? "open" : "closed")}-{text * 10}"));
        string?[] labels = ["Hide terminal", "Chat", "Restart"];
        List<Button> still = [Pill(window), .. Buttons(window).Where(b => labels.Contains(b.Content as string, StringComparer.Ordinal))];
        Assert.Equal(3, still.Count);
        var spots = still.ConvertAll(b => Area(b, window));

        if (open)
        {
            Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Message Mate", StringComparison.Ordinal)).Focus());
            view.Fit(default, 270);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(spots, still.ConvertAll(b => Area(b, window)));
            view.Fit(default, 0);
            Dispatcher.UIThread.RunJobs();
        }

        // what the terminal does when its link drops
        foreach (var button in Buttons(window).Where(static b => Named(b, "Type") || Named(b, "Fit to phone")).ToList())
        {
            button.IsVisible = false;
        }

        Dispatcher.UIThread.RunJobs();
        Assert.Equal(spots, still.ConvertAll(b => Area(b, window)));
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task At_the_largest_text_the_computer_goes_under_the_name_on_the_closed_phone(bool open) => OnUi(4, () =>
    {
        var (window, width, _) = Open("6-home", open);
        var chip = Area(Pill(window), window);
        var title = Area(Title(window), window);
        Assert.True(open || chip.Top >= title.Bottom - 0.5, $"the computer is at {chip}, the name at {title}");
        Assert.True(chip.Right <= width && chip.Left >= 0, $"the computer is at {chip}");
        window.Close();
    });

    // why: "Hide keyboard" takes the row's right end while a message is typed
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task Hide_keyboard_lies_on_nothing_of_the_title_s_row(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, view) = Open("9-mate", open);
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        view.Fit(open ? default : new Thickness(0, 0, 85, 0), 270);
        Dispatcher.UIThread.RunJobs();

        var hide = Area(Assert.Single(Buttons(window), static b => string.Equals(AutomationProperties.GetName(b), "Hide keyboard", StringComparison.Ordinal)), window);
        var others = Buttons(window).Where(static b => string.Equals(b.Content as string, "Terminal", StringComparison.Ordinal) || string.Equals(b.Content as string, "Restart", StringComparison.Ordinal))
            .Select(b => Area(b, window)).Append(Area(Title(window), window));
        Assert.All(others, other => Assert.False(hide.Intersects(other), $"Hide keyboard at {hide} lies on {other}"));
        window.Close();
    });

    // The closed phone is 466 wide, with the clock's column of 85 points on its right.
    private static (Window Window, double Width, PhoneView View) Open(string fixture, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = open ? 866 : 466, Height = open ? 669 : 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Fit(open ? default : new Thickness(0, 0, 85, 0), 0);
        Dispatcher.UIThread.RunJobs();
        return (window, open ? 866 : 381, view);
    }

    private static void Choose(Window window, string tab)
    {
        var button = Buttons(window).Single(b => b.Classes.Contains("tab") && string.Equals(AutomationProperties.GetName(b), tab, StringComparison.Ordinal));
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    // No point of a pill's outline, round at both ends, lies outside a corner of radius 55.
    private static void ClearOfTheCorner(Rect area)
    {
        const double corner = 55;
        var round = area.Height / 2;
        for (var degrees = 0; degrees <= 90; degrees++)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            var (x, y) = (area.Left + round - (round * cos), area.Top + round - (round * sin));
            if (x < corner && y < corner)
            {
                Assert.True(Math.Sqrt(((corner - x) * (corner - x)) + ((corner - y) * (corner - y))) <= corner, string.Create(CultureInfo.InvariantCulture, $"the corner cuts {area} at {x}, {y}"));
            }
        }
    }

    private static bool Named(Button button, string name) => string.Equals(AutomationProperties.GetName(button), name, StringComparison.Ordinal);

    private static IEnumerable<Button> Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);

    private static Button Pill(Window window) => Buttons(window).Single(static b => string.Equals(AutomationProperties.GetName(b), "studio-mac, computers", StringComparison.Ordinal));

    private static TextBlock Title(Window window) => window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title"));

    // How far down the tab's own page starts.
    private static double HeaderOf(Window window)
    {
        var page = window.GetVisualDescendants().OfType<DockPanel>().Single(static p => string.Equals(p.Name, "TabPage", StringComparison.Ordinal));
        return page.Children[^1].Bounds.Top;
    }

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TitleRowTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
