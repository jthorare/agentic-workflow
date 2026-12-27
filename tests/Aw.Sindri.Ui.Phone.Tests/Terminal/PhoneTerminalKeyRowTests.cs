using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The key bar under the terminal is one row. It shows all eight keys while their words fit, and is swiped sideways when they don't.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalKeyRowTests
{
    private const double Largest = 53d / 17;

    private static readonly string[] _names = ["Esc", "Tab", "Ctrl", "Left", "Up", "Down", "Right", "Paste"];

    private readonly FakeTerminals _terminals = new();

    // 433 is one of the two panes of the open phone
    [Theory]
    [InlineData("closed", 381, 1.0)]
    [InlineData("wall", 360, 1.0)]   // the closed phone's Wall: a key is narrower than 44, and all eight still show
    [InlineData("pane", 433, 1.0)]
    [InlineData("open", 866, 1.0)]
    [InlineData("open-large", 866, 1.5)]
    public Task All_eight_keys_show_in_one_row_without_a_swipe_while_their_words_fit(string name, int width, double text) => OnUi(text, async () =>
    {
        var (terminal, link) = Open();
        using var shown = terminal;
        var window = await Live(terminal, link, width);
        FrameFile.Save(window, "phone-terminal-keys-" + name);

        var keys = Keys(window);
        var areas = keys.ConvertAll(k => new Rect(k.TranslatePoint(default, window)!.Value, k.Bounds.Size));
        _ = Assert.Single(areas.Select(static a => a.Y).Distinct());
        Assert.All(areas, a => Assert.True(a.Left >= 0 && a.Right <= width && a.Height >= 44, string.Create(CultureInfo.InvariantCulture, $"{a} in {width}")));
        Assert.True(areas.Max(static a => a.Width) - areas.Min(static a => a.Width) <= 1, "the keys differ in width");
        var row = Row(keys);
        Assert.True(row.Extent.Width <= row.Viewport.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"the row is {row.Extent.Width} in {row.Viewport.Width}"));
        window.Close();
    });

    [Theory]
    [InlineData("closed-large", 381, 1.5)]
    [InlineData("closed-largest", 381, Largest)]
    [InlineData("pane-large", 433, 1.5)]
    [InlineData("narrow", 300, 1.0)]
    public Task Keys_whose_words_don_t_fit_are_swiped_in_the_same_row(string name, int width, double text) => OnUi(text, async () =>
    {
        var (terminal, link) = Open();
        using var shown = terminal;
        var window = await Live(terminal, link, width);
        FrameFile.Save(window, "phone-terminal-keys-" + name);

        var keys = Keys(window);
        var row = Row(keys);
        _ = Assert.Single(keys.Select(static k => k.Bounds.Y).Distinct());
        foreach (var key in keys)
        {
            var words = key.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.True(key.Bounds.Width >= 44 && key.Bounds.Height >= 44, $"{words.Text} is {key.Bounds.Size}");
            Assert.True(words.TextLayout.TextLines.Count == 1 && words.TextLayout.Width <= words.Bounds.Width + 0.5, $"{words.Text} is cut");
        }

        Assert.True(row.Extent.Width > row.Viewport.Width, "nothing to swipe to");

        // the hint that there is more: the edge cuts a key near its middle
        var cut = Assert.Single(keys, k => Left(k, row) < row.Bounds.Width && Left(k, row) + k.Bounds.Width > row.Bounds.Width);
        var seen = (row.Bounds.Width - Left(cut, row)) / cut.Bounds.Width;
        Assert.True(seen is > 0.3 and < 0.7, string.Create(CultureInfo.InvariantCulture, $"{seen} of the key at the edge shows"));

        row.Offset = new Vector(row.Extent.Width, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Left(keys[^1], row) + keys[^1].Bounds.Width <= row.Bounds.Width + 0.5, "Paste can't be reached");
        window.Close();
    });

    // the finger starts on a key and moves the row away from the end it is at: Esc and Ctrl at the start, Paste at the far end
    [Theory]
    [InlineData(0, -100, false)]
    [InlineData(2, -100, false)]
    [InlineData(7, 100, false)]
    [InlineData(7, 100, true)]   // a slow machine: time passes between the swipe and the tap
    public Task A_swipe_that_starts_on_a_key_presses_nothing_and_leaves_the_keyboard_up(int start, int by, bool later) => OnUi(1.5, async () =>
    {
        var (terminal, link) = Open();
        using var shown = terminal;
        var window = await Live(terminal, link, 381);
        await window.Clipboard!.SetTextAsync("ls");
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();
        _ = box.Focus();
        var keys = Keys(window);
        var row = Row(keys);
        row.Offset = new Vector(by > 0 ? row.Extent.Width : 0, 0);
        Dispatcher.UIThread.RunJobs();
        var before = row.Offset.X;
        // why: this swipe sometimes leaves the row where it was (issue 6860): the failure says what the finger hit and who moved the row
        var said = Told(window, row);
        await Fingers.Swipe(window, row, Middle(keys[start], window), new Vector(by, 0));

        Assert.True(Math.Abs(row.Offset.X - before) > 50, string.Create(CultureInfo.InvariantCulture, $"the row moved from {before} to {row.Offset.X}: {said}"));
        Assert.Empty(_terminals.Sent);
        Assert.False(((ToggleButton)keys[2]).IsChecked);
        Assert.True(box.IsFocused, "the keyboard closed");
        // what a loaded machine does between two lines of a test
        RealTime.Sleep(TimeSpan.FromMilliseconds(later ? 150 : 0));

        // a tap still presses; Up is on screen wherever the row stands
        var up = Middle(keys[4], window);
        window.TouchEnd(window.TouchBegin(up), up);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["""{"t":"key","key":"Up"}"""], _terminals.Sent, StringComparer.Ordinal);
        Assert.True(box.IsFocused, "a tap closed the keyboard");
        window.Close();
    });

    // what was pressed, each scroll gesture, and each change of the row's place and size with who made it
    private static StringBuilder Told(Window window, ScrollViewer row)
    {
        var said = new StringBuilder();
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => said.AppendLine(CultureInfo.InvariantCulture, $"pressed {(e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) switch { { } key => AutomationProperties.GetName(key), _ => e.Source?.GetType().Name }}"), handledEventsToo: true);
        row.AddHandler(InputElement.ScrollGestureEvent, (_, e) => said.AppendLine(CultureInfo.InvariantCulture, $"gesture {e.Delta.X}"), handledEventsToo: true);
        row.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.OffsetProperty || e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty)
            {
                _ = said.AppendLine(CultureInfo.InvariantCulture, $"{e.Property.Name} {e.OldValue} to {e.NewValue}").AppendLine(Environment.StackTrace);
            }
        };
        return said;
    }

    private static Point Middle(Button key, Window window) => key.TranslatePoint(new Point(key.Bounds.Width / 2, key.Bounds.Height / 2), window)!.Value;

    [Fact]
    public Task Opening_and_closing_the_phone_leaves_no_gap_and_cuts_no_key() => OnUi(1.5, async () =>
    {
        var (terminal, link) = Open();
        using var shown = terminal;
        var window = await Live(terminal, link, 381);
        var keys = Keys(window);
        var row = Row(keys);
        row.Offset = new Vector(row.Extent.Width, 0);
        Dispatcher.UIThread.RunJobs();

        window.Width = 866;
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(Left(keys[0], row), 0, 1);
        Assert.InRange(Left(keys[^1], row) + keys[^1].Bounds.Width, 864, 866);
        Assert.True(row.Extent.Width <= row.Viewport.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"the row is {row.Extent.Width} in {row.Viewport.Width}"));

        window.Width = 381;
        Dispatcher.UIThread.RunJobs();

        Assert.True(row.Extent.Width > row.Viewport.Width, "nothing to swipe to");
        Assert.InRange(row.Offset.X, 0, row.Extent.Width - row.Viewport.Width);
        Assert.All(keys, static k => Assert.True(k.Bounds.Width >= 44 && k.Bounds.Height >= 44, k.Bounds.Size.ToString()));
        window.Close();
    });

    private (PhoneTerminal, FakeTerminals.FakeLink) Open()
    {
        var link = _terminals.Add();
        return (new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1")), link);
    }

    private static async Task<Window> Live(PhoneTerminal terminal, FakeTerminals.FakeLink link, int width)
    {
        var window = new Window { Width = width, Height = 678, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        link.Say(FakeTerminals.Frame);
        for (var i = 0; i < 500 && !Keys(window)[0].IsEffectivelyEnabled; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(Keys(window)[0].IsEffectivelyEnabled, "the picture never went live");
        return window;
    }

    private static List<Button> Keys(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => _names.Contains(AutomationProperties.GetName(b), StringComparer.Ordinal))];

    private static ScrollViewer Row(List<Button> keys)
    {
        var row = keys[0].FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(row);
        return row;
    }

    private static double Left(Button key, ScrollViewer row) => key.TranslatePoint(default, row)!.Value.X;

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalKeyRowTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
