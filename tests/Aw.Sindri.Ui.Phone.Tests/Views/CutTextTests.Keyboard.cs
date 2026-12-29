using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>The line and its box with the keyboard up.</content>
public sealed partial class CutTextTests
{
    // why: iOS's largest text is 53 points where 17 is the default
    private const double Largest = 53d / 17;

    // the closed phone and the open one, each with its keyboard
    private static readonly (double Width, double Height, double Keyboard) Closed = (381, 678, 304);
    private static readonly (double Width, double Height, double Keyboard) Opened = (866, 669, 268);

    [Theory]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task A_pasted_cut_shows_over_the_keyboard(string fixture, string name, int most, string words) => OnUi(async () =>
    {
        foreach (var (scale, screen) in new[] { (1d, Closed), (Largest, Closed), (1d, Opened), (Largest, Opened) })
        {
            await AtTextSize(scale, async () =>
            {
                var (window, view, box) = Open(fixture, name, screen.Width, screen.Height);
                TypeIn(view, box, screen.Keyboard);

                await Paste(window, box, new string('x', most + 1));
                Dispatcher.UIThread.RunJobs();

                AssertOverKeyboard(window, words, screen.Keyboard);
                AssertBoxShowsALine(window, box, screen.Keyboard);
                window.Close();
            });
        }
    });

    // why: a letter that does not fit changes no text, so only the line itself can bring the page to it
    [Theory]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task A_typed_cut_shows_over_the_keyboard(string fixture, string name, int most, string words) => OnUi(async () =>
    {
        foreach (var (scale, screen) in new[] { (1d, Closed), (Largest, Closed), (1d, Opened), (Largest, Opened) })
        {
            await AtTextSize(scale, () =>
            {
                var (window, view, box) = Open(fixture, name, screen.Width, screen.Height);
                box.Text = new string('x', most);
                box.CaretIndex = most;
                TypeIn(view, box, screen.Keyboard);

                window.KeyTextInput("y");
                Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();

                AssertOverKeyboard(window, words, screen.Keyboard);
                AssertBoxShowsALine(window, box, screen.Keyboard);
                window.Close();
                return Task.CompletedTask;
            });
        }
    });

    // why: Start's place is worked out from the box's height, which the keyboard lowers once the box and its line are kept together
    [Theory]
    [InlineData(33d / 17)]
    [InlineData(Largest)]
    public Task Start_stays_where_it_is_when_the_line_comes(double scale) => OnUi(() => AtTextSize(scale, async () =>
    {
        var (window, view, box) = Open("9-start", "PromptBox");
        TypeIn(view, box, Closed.Keyboard);
        var start = view.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "StartButton", StringComparison.Ordinal));
        var stood = start.Parent;

        await Paste(window, box, new string('x', 8001));
        Dispatcher.UIThread.RunJobs();

        Assert.Single(Lines(window, Cut8000));
        Assert.Same(stood, start.Parent);
        window.Close();
    }));

    [Fact]
    public Task The_line_leaves_the_chat_box_a_whole_line_at_the_largest_text() => OnUi(() => AtTextSize(Largest, async () =>
    {
        var (window, view, box) = Open("12-session-chat", "Message");
        TypeIn(view, box, Closed.Keyboard);

        await Paste(window, box, new string('x', 4001));
        Dispatcher.UIThread.RunJobs();

        Assert.Single(Lines(window, Cut4000));
        AssertBoxShowsALine(window, box, Closed.Keyboard);
        window.Close();
    }));

    // why: the line over the box and the cut line under it would leave the box no room
    [Fact]
    public Task The_cut_line_takes_the_place_of_the_line_over_the_chat_box() => OnUi(() => AtTextSize(Largest, async () =>
    {
        var (window, view, box) = Open("12k-session-waiting", "Message");
        TypeIn(view, box, Closed.Keyboard);
        Assert.Single(Working(window));

        await Paste(window, box, new string('x', 4001));
        Dispatcher.UIThread.RunJobs();

        Assert.Single(Lines(window, Cut4000));
        Assert.Empty(Working(window));
        AssertBoxShowsALine(window, box, Closed.Keyboard);

        box.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();

        Assert.Single(Working(window));
        window.Close();
    }));

    private static TextBlock[] Working(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Working", StringComparison.Ordinal) == true)];

    private static async Task AtTextSize(double scale, Func<Task> body)
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, scale);
        try
        {
            await body();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    }

    private static void TypeIn(PhoneView view, TextBox box, double keyboard)
    {
        Assert.True(box.Focus());
        view.Fit(default, keyboard);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // the whole line, inside the page that scrolls it and over the keyboard
    private static void AssertOverKeyboard(Window window, string words, double keyboard)
    {
        var line = Assert.Single(Lines(window, words));
        var (at, page) = (Area(line, window), Area(line.GetVisualAncestors().OfType<ScrollViewer>().First(), window));
        Assert.True(at.Top >= page.Top - 0.5 && at.Bottom <= Math.Min(page.Bottom, window.Height - keyboard) + 0.5, $"the line stands at {at}, the page at {page}");
    }

    // as much of the box's text as one line takes, over the keyboard
    private static void AssertBoxShowsALine(Window window, TextBox box, double keyboard)
    {
        var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var port = words.GetVisualAncestors().OfType<ScrollViewer>().First();
        var seen = Area(port, window).Intersect(new Rect(0, 0, window.Width, window.Height - keyboard));
        foreach (var above in port.GetVisualAncestors().OfType<Control>().Where(static a => a.ClipToBounds))
        {
            seen = seen.Intersect(Area(above, window));
        }

        Assert.True(seen.Height >= words.TextLayout.TextLines[0].Height - 0.5, $"the box shows {seen}");
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
}
