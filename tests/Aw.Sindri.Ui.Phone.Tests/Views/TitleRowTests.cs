using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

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

        var pill = Pill(window);
        var chip = Area(pill, window);
        var title = Area(Title(window), window);
        Assert.InRange(chip.Center.Y - title.Center.Y, -1, 1);
        Assert.True(chip is { Left: >= 16, Height: >= 44, Width: >= 90 } && chip.Right <= title.Left, $"the computer is at {chip}, the name at {title}");
        Assert.True(title.Right <= width - 51.5, $"the name is at {title}");
        Assert.True(Header >= HeaderOf(window) - 0.5, $"the header takes {HeaderOf(window)}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_finger_on_the_computer_where_it_is_painted_finds_it(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, _) = Open("6-home", open);
        var pill = Pill(window);
        var area = Area(pill, window);
        foreach (var spot in (Point[])[area.Center, new(area.Left + 24, area.Top + 2), new(area.Right - 24, area.Bottom - 2)])
        {
            var hit = Assert.IsAssignableFrom<Visual>(window.InputHitTest(spot));
            Assert.Contains(pill, hit.GetSelfAndVisualAncestors());
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_long_computer_name_is_cut_beside_the_tab_s_name(double text, bool open) => OnUi(text, () =>
    {
        var (window, width, _) = Open("6-home", open);
        var pill = Pill(window);
        var name = pill.GetVisualDescendants().OfType<TextBlock>().Single();
        name.Text = "the-build-computer-under-the-desk-in-the-second-office-by-the-window-on-the-left-hand-side";
        Dispatcher.UIThread.RunJobs();

        var chip = Area(pill, window);
        var title = Area(Title(window), window);
        Assert.InRange(chip.Center.Y - title.Center.Y, -1, 1);
        Assert.True(chip.Right <= title.Left && title.Right <= width, $"the computer is at {chip}, the name at {title}");
        Assert.Contains(name.TextLayout.TextLines, static l => l.HasCollapsed);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_computer_stays_where_it_is_while_the_link_comes_back(bool open) => OnUi(1, () =>
    {
        static Rect Spot(string fixture, bool open)
        {
            var (window, _, _) = Open(fixture, open);
            var pill = Pill(window);
            var page = window.GetVisualDescendants().OfType<DockPanel>().Single(static p => string.Equals(p.Name, "TabPage", StringComparison.Ordinal));
            var spot = new Rect(pill.TranslatePoint(default, page)!.Value, pill.Bounds.Size);
            window.Close();
            return spot;
        }

        Assert.Equal(Spot("6-home", open), Spot("4b-home-reconnecting", open));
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
