using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What a person sees first on Usage, Computers and the computer form, on both of the Duo's screens.</summary>
[Trait("Lane", "integration")]
public sealed class DuoPolishTests
{
    private const double Closed = 381;
    private const double Opened = 866;

    [Theory]
    [InlineData("2-add-computer", false)]
    [InlineData("2-add-computer", true)]
    [InlineData("7f-needs-you-writing", false)]
    [InlineData("7f-needs-you-writing", true)]
    [InlineData("9-mate", false)]
    [InlineData("9-mate", true)]
    public Task A_placeholder_reads_at_4_5_to_1_or_more(string fixture, bool dark) => OnUi(1, () =>
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var window = Show(fixture, Closed);
            var boxes = All<TextBox>(window).Where(static b => b.Classes.Contains("phone") && b.PlaceholderText is { Length: > 0 }).ToList();
            Assert.NotEmpty(boxes);
            foreach (var box in boxes)
            {
                var words = box.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "PART_Placeholder", StringComparison.Ordinal));
                var ink = Assert.IsType<ISolidColorBrush>(words.Foreground, exactMatch: false);
                var paper = Assert.IsType<ISolidColorBrush>(box.Background, exactMatch: false).Color;
                var drawn = Color.FromArgb((byte)Math.Round(ink.Color.A * ink.Opacity * words.Opacity, MidpointRounding.AwayFromZero), ink.Color.R, ink.Color.G, ink.Color.B);
                var ratio = Wcag.Contrast(Hex(drawn), Hex(paper));
                Assert.True(ratio >= 4.5, string.Create(CultureInfo.InvariantCulture, $"{box.PlaceholderText}: {drawn} on {paper} is {ratio:0.00}:1"));
            }

            window.Close();
        }
        finally
        {
            Application.Current.RequestedThemeVariant = ThemeVariant.Default;
        }
    });

    [Fact]
    public Task A_stopped_agent_comes_before_the_limits_and_is_a_button() => OnUi(1, () =>
    {
        var window = Show("10-usage", Closed);
        var (stopped, limits) = (Named(window, "Stopped"), Named(window, "Limits"));

        Assert.True(stopped.Bottom <= limits.Top, $"stopped at {stopped}, limits at {limits}");
        var row = Assert.Single(All<Button>(window), static b => AutomationProperties.GetName(b)?.StartsWith("api, Stopped at its weekly limit, resets ", StringComparison.Ordinal) == true);
        Assert.True(row.Bounds.Height >= 44);
        Assert.DoesNotContain(All<TextBlock>(window), static t => t.Text?.Contains("UTC", StringComparison.Ordinal) == true);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task The_open_phone_puts_the_limits_beside_who_is_stopped_and_folding_stacks_them(double text) => OnUi(text, () =>
    {
        var window = Show("10-usage", Opened);
        var (stopped, limits) = (Named(window, "Stopped"), Named(window, "Limits"));
        Assert.True(stopped.Right <= limits.Left && limits.Width < 430, $"stopped at {stopped}, limits at {limits}");

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named(window, "Stopped").Bottom <= Named(window, "Limits").Top);
        window.Close();
    });

    [Theory]
    [InlineData("1-computers")]
    [InlineData("10-usage")]
    public Task The_last_row_of_a_card_draws_no_line_over_the_cards_edge(string fixture) => OnUi(1, () =>
    {
        var window = Show(fixture, Closed);
        var cards = All<Border>(window).Where(static b => b.Classes.Contains("phone-card"))
            .Select(static c => c.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("row")).ToList())
            .Where(static rows => rows.Count > 0).ToList();

        Assert.NotEmpty(cards);
        Assert.All(cards, static rows =>
        {
            Assert.Equal(default, rows[^1].BorderThickness);
            Assert.All(rows.SkipLast(1), static r => Assert.Equal(new Thickness(0, 0, 0, 1), r.BorderThickness));
        });
        window.Close();
    });

    [Theory]
    [InlineData("1-computers", false)]
    [InlineData("1c-computers-none-connected", true)]
    public Task Add_computer_leads_only_while_none_is_connected(string fixture, bool leads) => OnUi(1, () =>
    {
        var window = Show(fixture, Closed);
        var add = All<Button>(window).Single(static b => string.Equals(b.Content as string, "Add computer", StringComparison.Ordinal));

        Assert.Equal((leads, !leads), (add.Classes.Contains("primary"), add.Classes.Contains("quiet")));
        Assert.Equal(leads ? 0 : 1, All<Button>(window).Count(static b => b.Classes.Contains("live")));
        window.Close();
    });

    [Fact]
    public Task Edit_shares_the_row_of_the_title_and_no_status_breaks_apart() => OnUi(1, () =>
    {
        var window = Show("1-computers", Closed);
        var texts = All<TextBlock>(window);
        var title = Area(texts.Single(static t => string.Equals(t.Text, "Computers", StringComparison.Ordinal)), window);
        var edit = Area(All<Button>(window).Single(static b => string.Equals(b.Content as string, "Edit", StringComparison.Ordinal)), window);

        Assert.InRange(title.Center.Y - edit.Center.Y, -1, 1);
        Assert.All(texts.Where(static t => t.Classes.Contains("standing")), static t => Assert.Single(t.TextLayout.TextLines));
        window.Close();
    });

    [Theory]
    [InlineData(Closed, 678)]
    [InlineData(Opened, 669)]
    public Task The_forms_button_stays_over_the_keyboard_with_nothing_scrolled(double width, double height) => OnUi(1, () =>
    {
        var window = Show("2-add-computer", width, height);
        var keyboard = height * 0.4;
        Assert.IsType<PhoneView>(window.Content).Fit(default, keyboard);
        Dispatcher.UIThread.RunJobs();

        var add = Area(All<Button>(window).Single(static b => b.Classes.Contains("primary")), window);
        Assert.InRange(add.Bottom, 0, height - keyboard);
        window.Close();
    });

    [Theory]
    [InlineData("2-add-computer", true)]
    [InlineData("2k-add-computer-key", false)]
    public Task The_form_shows_one_way_to_sign_in_and_which(string fixture, bool password) => OnUi(1, () =>
    {
        var window = Show(fixture, Closed);

        Assert.Equal(password, All<TextBox>(window).Exists(static b => string.Equals(b.Name, "PasswordBox", StringComparison.Ordinal)));
        var chosen = Assert.Single(All<Button>(window), static b => b.Classes.Contains("segment") && b.Classes.Contains("on"));
        Assert.Equal(password ? "Sign in with: Password, chosen" : "Sign in with: SSH key, chosen", AutomationProperties.GetName(chosen));
        window.Close();
    });

    // A holder as wide as the widest tab's name, and a computer's name that reaches under that empty room but not under the name.
    [Theory]
    [InlineData(130, 190.5)]
    [InlineData(170, 219)]
    public Task A_short_name_stays_in_the_middle_beside_a_wide_computer(double computer, double middle) => OnUi(1, () =>
    {
        var name = new Border { Width = 50, Height = 20, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        var row = new TitleRow { Children = { new Panel { Children = { new Border { Width = 82, Height = 20 }, name } }, new Border { Width = computer, Height = 44 }, new Border(), new Border(), new Border { Width = 44, Height = 44 } } };
        var window = new Window { Width = Closed, Height = 200, Content = row };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(middle, Area(name, window).Center.X, 1.0);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.65)]
    public Task A_row_s_progress_line_never_ends_between_a_mark_and_its_word(double text) => OnUi(text, () =>
    {
        var window = Show("6-home", 381);
        var rails = All<TextBlock>(window).Where(static t => t.Text?.Contains("Merged", StringComparison.Ordinal) == true && t.Text.Contains("Agent", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(rails);
        foreach (var rail in rails)
        {
            var words = rail.Text!;   // why: the query kept only blocks with a text
            Assert.All(
                rail.TextLayout.TextLines.Select(l => words.Substring(l.FirstTextSourceIndex, Math.Min(l.Length, words.Length - l.FirstTextSourceIndex)).TrimEnd()),
                static line => Assert.True(line.Length == 0 || char.IsLetter(line[^1]), $"a line ends with its mark: '{line}'"));
        }

        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task A_switch_is_drawn_in_the_middle_of_its_row(double text) => OnUi(text, () =>
    {
        var window = Show("L3-lock-settings", Closed);
        var row = Assert.Single(All<ToggleSwitch>(window));
        var drawn = row.GetVisualDescendants().OfType<Border>().Single(static b => string.Equals(b.Name, "OuterBorder", StringComparison.Ordinal));
        var label = All<TextBlock>(window).Single(static t => string.Equals(t.Text, "Lock Sindri", StringComparison.Ordinal));

        Assert.InRange(Area(drawn, window).Center.Y - Area(label, window).Center.Y, -1, 1);
        window.Close();
    });

    [Fact]
    public Task Every_mark_of_a_cards_progress_is_in_the_apps_own_font() => OnUi(1, () =>
    {
        var window = Show("6c-boards-nineteen", Closed);
        var rails = All<TextBlock>(window).Where(static t => t.Text?.Contains("\u00A0Agent", StringComparison.Ordinal) == true).ToList();

        Assert.Contains(rails, static t => t.Text!.Contains(CardLook.Running, StringComparison.Ordinal));   // why: the query kept only blocks with a text
        Assert.All(rails, static rail => Assert.Single(
            rail.TextLayout.TextLines.SelectMany(static l => l.TextRuns).OfType<ShapedTextRun>().Select(static r => r.GlyphRun.GlyphTypeface.FamilyName).Distinct(StringComparer.Ordinal)));
        window.Close();
    });

    private static string Hex(Color color) => $"#{color.A:x2}{color.R:x2}{color.G:x2}{color.B:x2}";

    private static Window Show(string fixture, double width, double height = 678)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<T> All<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static Rect Named(Window window, string name) => Area(All<ItemsControl>(window).Single(c => string.Equals(c.Name, name, StringComparison.Ordinal)), window);

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DuoPolishTests).Assembly).Dispatch(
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
