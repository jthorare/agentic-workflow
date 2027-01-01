using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>A terminal's row at the largest text the phone can report, on the closed iPhone Duo with its status column and its keyboard up.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallLargestTextTests
{
    private const double Largest = 53d / 17;   // iOS's body at its largest setting over its default
    private const double Column = 85;

    [Theory]
    [InlineData("8d-card-terminal", "Retry the order export when the bucket is slow")]
    [InlineData("9c-mate-terminal", "Mate")]
    public Task The_row_still_says_which_session_it_is(string screen, string name) => WallScreen.OnUi(Largest, async () =>
    {
        var (window, view) = await Open(screen);

        var label = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && string.Equals(t.Text, name, StringComparison.Ordinal) && !t.GetVisualAncestors().OfType<Button>().Any());
        var seen = name.Length > 8 ? name[..8] + "…" : name;
        var needs = new FormattedText(seen, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight), label.FontSize, Brushes.White).Width;
        Assert.True(label.Bounds.Width >= needs - 0.5, string.Create(CultureInfo.InvariantCulture, $"\"{seen}\" needs {needs} points at size {label.FontSize} and has {label.Bounds.Width}"));
        foreach (var button in Buttons(window, "Back", "Type", "Fit to phone"))
        {
            var area = Area(button, window);
            Assert.True(area.Height >= 44 && area.Width >= 44 && area.X >= 0 && area.Right <= 381 - Column + 0.5, $"{AutomationProperties.GetName(button)} stands at {area}");
            Assert.InRange(Area(label, window).Center.Y, area.Y, area.Bottom);
        }

        FrameFile.Save(window, $"phone-largest-{screen}");
        window.Close();
    });

    // 296 is the closed phone without its status column
    [Fact]
    public Task A_long_name_on_the_wall_shows_its_first_letters() => WallScreen.OnUi(Largest, async () =>
    {
        using var wall = await WallScreen.Show(40, 296);
        var label = wall.Window.GetVisualDescendants().OfType<TextBlock>().First(static t => t.FindAncestorOfType<Button>() is { } pill && pill.Classes.Contains("pill") && pill.Classes.Contains("primary"));
        var needs = new FormattedText("the samp…", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight), label.FontSize, Brushes.White).Width;
        Assert.True(label.Bounds.Width >= needs - 0.5, string.Create(CultureInfo.InvariantCulture, $"the name needs {needs} points and has {label.Bounds.Width}"));
        FrameFile.Save(wall.Window, "phone-largest-wall-long-name");
    });

    // why: a row too narrow for the name beside its buttons must not cut the name or the buttons
    [Fact]
    public Task A_row_with_no_room_beside_the_name_puts_its_buttons_below_it() => WallScreen.OnUi(Largest, async () =>
    {
        using var wall = await WallScreen.Show(40, 240);
        var label = wall.Window.GetVisualDescendants().OfType<TextBlock>().First(static t => t.FindAncestorOfType<Button>() is { } pill && pill.Classes.Contains("pill") && pill.Classes.Contains("primary"));
        var name = wall.Area(label);
        var chat = wall.Area(Assert.Single(wall.Buttons("Chat with " + label.Text)));

        Assert.True(chat is { Width: >= 44, Height: >= 44 } && chat.Top >= name.Bottom - 0.5 && chat.Right <= 240.5, $"Chat is {chat}, the name {name}");
        FrameFile.Save(wall.Window, "phone-largest-wall-buttons-below");
    });

    // why: a face chosen from the width of the face before it can flip on every pass and never rest
    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(Largest)]
    public Task Back_s_face_settles_at_every_width(double text) => WallScreen.OnUi(text, async () =>
    {
        const int Narrow = 250;
        const int Wide = 700;
        var (window, _) = await Open("8d-card-terminal");
        var back = Assert.Single(Buttons(window, "Back"));
        var row = (Control)back.GetVisualParent()!;
        var name = row.GetVisualChildren().OfType<TextBlock>().Single();
        double At(int width) => Rest(window, row, back, width);

        var word = At(Wide);
        var up = new List<double>();
        for (var width = Narrow; width <= Wide; width++)
        {
            var seen = At(width);
            var arrow = row.Bounds.Width - (word + 8) < (5.5 * name.FontSize);
            Assert.True(arrow == (seen < (word - 0.5)), string.Create(CultureInfo.InvariantCulture, $"at {width} the row is {row.Bounds.Width} and \"Back\" {seen}, its word {word}"));
            up.Add(seen);
        }

        // the sweep tests nothing unless it saw both faces
        Assert.Contains(up, seen => seen < word - 0.5);
        Assert.Contains(up, seen => seen >= word - 0.5);
        Tell(text, Narrow + up.FindLastIndex(seen => seen < word - 0.5), At, row);
        for (var width = Wide; width >= Narrow; width--)
        {
            Assert.Equal(up[width - Narrow], At(width), 0.5);
        }

        window.Close();
    });

    // the width of "Back" once the layout is at rest, which two more passes must not change
    private static double Rest(Window window, Control row, Button back, int width)
    {
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
        var first = back.Bounds.Width;
        for (var pass = 0; pass < 2; pass++)
        {
            row.InvalidateMeasure();
            Dispatcher.UIThread.RunJobs();
            Assert.True(Math.Abs(back.Bounds.Width - first) < 0.5, string.Create(CultureInfo.InvariantCulture, $"at {width} \"Back\" was {first} wide and then {back.Bounds.Width}"));
        }

        return first;
    }

    // where the arrow shows, for whoever looks at it in the simulator
    private static void Tell(double text, int last, Func<int, double> at, Control row)
    {
        // why: the headless session always gives a test its output
        var output = TestContext.Current.TestOutputHelper!;
        var arrow = at(last);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"text {text:0.##}: arrow up to a usable width of {last}, row {row.Bounds.Width}, \"Back\" {arrow}"));
        // a new window width drops the column that Open set, so the closed phone is its width less the column
        var closed = at(381 - (int)Column);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"text {text:0.##}: closed, row {row.Bounds.Width}, \"Back\" {closed}"));
    }

    [Fact]
    public Task Back_keeps_its_word_where_there_is_room_and_its_name_where_there_is_none() => WallScreen.OnUi(1, async () =>
    {
        var (window, _) = await Open("8d-card-terminal");
        Assert.False(Assert.IsType<BackFace>(Assert.Single(Buttons(window, "Back")).Content).Short);
        window.Close();
    });

    // why: a screen reader found a "Type" under the button that says "Hide keyboard"
    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task The_words_that_are_not_seen_are_not_read(double text) => WallScreen.OnUi(text, async () =>
    {
        var (window, _) = await Open("8d-card-terminal");
        var button = Assert.Single(Buttons(window, "Type"));
        Assert.DoesNotContain("Hide keyboard", Read(button), StringComparer.Ordinal);

        _ = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Hide keyboard", AutomationProperties.GetName(button));
        Assert.DoesNotContain("Type", Read(button), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Eighty_columns_stay_at_11_and_scroll_sideways() => WallScreen.OnUi(1, async () =>
    {
        var (window, _) = await Open("8e-card-terminal-80");
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single(static p => p.IsEffectivelyVisible);
        var scroll = pane.FindAncestorOfType<ScrollViewer>()!;

        Assert.Equal(11, pane.TerminalFontSize);
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width, string.Create(CultureInfo.InvariantCulture, $"{scroll.Extent.Width} in {scroll.Viewport.Width}"));
        FrameFile.Save(window, "phone-eighty-columns");
        window.Close();
    });

    private static async Task<(Window Window, PhoneView View)> Open(string screen)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(screen);
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        for (var i = 0; i < 500 && !(Buttons(window, "Type") is [{ IsEffectivelyEnabled: true }] && Buttons(window, "Fit to phone").Count == 1
            && window.GetVisualDescendants().OfType<TerminalPaneControl>().Any(static p => p.IsEffectivelyVisible && !p.Dimmed)); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        view.Fit(new Thickness(0, 0, Column, 0), 270);
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static List<Button> Buttons(Window window, params string[] names) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && names.Contains(AutomationProperties.GetName(b), StringComparer.Ordinal))];

    private static Rect Area(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static List<string> Read(Control control) => Read(ControlAutomationPeer.CreatePeerForElement(control));

    private static List<string> Read(AutomationPeer peer) => [.. peer.GetChildren().SelectMany(static child => Read(child).Prepend(child.GetName() ?? ""))];
}
