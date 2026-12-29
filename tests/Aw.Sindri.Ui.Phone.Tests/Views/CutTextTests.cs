using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A text too long for its box loses its end, and a line under the box says so.</summary>
[Trait("Lane", "integration")]
public sealed class CutTextTests
{
    private const string Cut4000 = "The text was cut at 4,000 characters.";
    private const string Cut8000 = "The text was cut at 8,000 characters.";
    private const double Keyboard = 304;

    [Theory]
    [InlineData("12-session-chat", "Message", 4000, Cut4000)]
    [InlineData("9-mate", "Message", 4000, Cut4000)]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task A_paste_that_is_too_long_says_so_under_the_box(string fixture, string name, int most, string words) => OnUi(async () =>
    {
        var (window, _, box) = Open(fixture, name);

        await Paste(window, box, new string('x', most));
        Assert.Equal(most, box.Text!.Length);
        Assert.Empty(Lines(window, words));

        box.Text = string.Empty;
        await Paste(window, box, new string('x', most + 1));

        Assert.Equal(most, box.Text!.Length);
        var line = Assert.Single(Lines(window, words));
        Assert.True(line.TranslatePoint(default, window)!.Value.Y >= box.TranslatePoint(new Point(0, box.Bounds.Height), window)!.Value.Y - 0.5);
        window.Close();
    });

    [Theory]
    [InlineData("12-session-chat", "Message", 4000, Cut4000)]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task The_line_goes_when_the_text_is_shortened(string fixture, string name, int most, string words) => OnUi(async () =>
    {
        var (window, _, box) = Open(fixture, name);
        await Paste(window, box, new string('x', most + 1));
        Assert.Single(Lines(window, words));

        box.Text = box.Text![..^1];
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(window, words));
        window.Close();
    });

    // why: the key press and the paste go two ways into the box
    [Fact]
    public Task A_letter_typed_into_a_full_box_says_so() => OnUi(() =>
    {
        var (window, _, box) = Open("12-session-chat", "Message");
        box.Text = new string('x', 4000);
        box.CaretIndex = 4000;
        Assert.True(box.Focus());

        window.KeyTextInput("y");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new string('x', 4000), box.Text);
        Assert.Single(Lines(window, Cut4000));
        window.Close();
        return Task.CompletedTask;
    });

    // why: the face and the accented e are two UTF-16 units each, and the woman at the computer is five
    [Theory]
    [InlineData("\U0001F600", 1)]
    [InlineData("\U0001F469\u200D\U0001F4BB", 4)]
    [InlineData("e\u0301", 1)]
    public Task A_sign_of_more_than_one_unit_is_left_out_whole(string sign, int room) => OnUi(async () =>
    {
        var (window, _, box) = Open("12-session-chat", "Message");
        var before = new string('x', 4000 - room);

        await Paste(window, box, before + sign + "tail");

        Assert.Equal(before, box.Text);
        Assert.Single(Lines(window, Cut4000));
        window.Close();
    });

    [Fact]
    public Task A_paste_in_the_middle_keeps_what_stood_after_it() => OnUi(async () =>
    {
        var (window, _, box) = Open("12-session-chat", "Message");
        box.Text = new string('a', 3000) + "end";
        box.CaretIndex = 3000;

        await window.Clipboard!.SetTextAsync(new string('b', 2000));
        box.Paste();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new string('a', 3000) + new string('b', 997) + "end", box.Text);
        Assert.Single(Lines(window, Cut4000));
        window.Close();
    });

    [Fact]
    public Task VoiceOver_hears_the_line_once() => OnUi(async () =>
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        List<string> said = [];
        var (window, view, box) = Open("9-start", "PromptBox");
        var marks = new SpokenMarks(view, new PhoneVoice((words, _) => said.Add(words), clock), static () => false);
        marks.Look();
        clock.Advance(TimeSpan.FromSeconds(2));

        await Paste(window, box, new string('x', 8001));
        marks.Look();
        Assert.True(box.Focus());
        window.KeyTextInput("y");
        Dispatcher.UIThread.RunJobs();
        marks.Look();

        Assert.Equal(Cut8000, Assert.Single(said, static s => s.Contains("cut at", StringComparison.Ordinal)));
        window.Close();
    });

    [Theory]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task A_pasted_cut_shows_over_the_keyboard(string fixture, string name, int most, string words) => OnUi(async () =>
    {
        var (window, view, box) = Open(fixture, name);
        TypeIn(view, box);

        await Paste(window, box, new string('x', most + 1));
        Dispatcher.UIThread.RunJobs();

        AssertOverKeyboard(window, words);
        window.Close();
    });

    // why: a letter that does not fit changes no text, so only the line itself can bring the page to it
    [Theory]
    [InlineData("6c-card", "Reply", 4000, Cut4000)]
    [InlineData("9-start", "PromptBox", 8000, Cut8000)]
    public Task A_typed_cut_shows_over_the_keyboard(string fixture, string name, int most, string words) => OnUi(() =>
    {
        var (window, view, box) = Open(fixture, name);
        box.Text = new string('x', most);
        box.CaretIndex = most;
        TypeIn(view, box);

        window.KeyTextInput("y");
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        AssertOverKeyboard(window, words);
        window.Close();
        return Task.CompletedTask;
    });

    // why: iOS's largest text is 53 points where 17 is the default
    [Fact]
    public Task The_line_leaves_the_chat_box_a_whole_line_at_the_largest_text() => OnUi(async () =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, 53d / 17);
        try
        {
            var (window, view, box) = Open("12-session-chat", "Message");
            TypeIn(view, box);

            await Paste(window, box, new string('x', 4001));
            Dispatcher.UIThread.RunJobs();

            Assert.Single(Lines(window, Cut4000));
            var words = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            var port = words.GetVisualAncestors().OfType<ScrollViewer>().First();
            var seen = Area(port, window).Intersect(new Rect(0, 0, window.Width, window.Height - Keyboard));
            foreach (var above in port.GetVisualAncestors().OfType<Control>().Where(static a => a.ClipToBounds))
            {
                seen = seen.Intersect(Area(above, window));
            }

            Assert.True(seen.Height >= words.TextLayout.TextLines[0].Height - 0.5, $"the box shows {seen}");
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Fact]
    public Task The_line_goes_when_a_whole_text_takes_the_place_of_the_cut_one() => OnUi(async () =>
    {
        var (window, _, box) = Open("12-session-chat", "Message");
        await Paste(window, box, new string('x', 4001));
        Assert.Single(Lines(window, Cut4000));

        await window.Clipboard!.SetTextAsync(new string('y', 4000));
        box.SelectAll();
        box.Paste();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new string('y', 4000), box.Text);
        Assert.Empty(Lines(window, Cut4000));
        window.Close();
    });

    private static void TypeIn(PhoneView view, TextBox box)
    {
        Assert.True(box.Focus());
        view.Fit(default, Keyboard);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // the whole line, inside the page that scrolls it and over the keyboard
    private static void AssertOverKeyboard(Window window, string words)
    {
        var line = Assert.Single(Lines(window, words));
        var (at, page) = (Area(line, window), Area(line.GetVisualAncestors().OfType<ScrollViewer>().First(), window));
        Assert.True(at.Top >= page.Top - 0.5 && at.Bottom <= Math.Min(page.Bottom, window.Height - Keyboard) + 0.5, $"the line stands at {at}, the page at {page}");
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static TextBlock[] Lines(Window window, string words) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal))];

    private static async Task Paste(Window window, TextBox box, string text)
    {
        await window.Clipboard!.SetTextAsync(text);
        box.CaretIndex = box.Text?.Length ?? 0;
        box.Paste();
        Dispatcher.UIThread.RunJobs();
    }

    // The page on the closed phone, with its box empty.
    private static (Window Window, PhoneView View, TextBox Box) Open(string fixture, string name)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Name, name, StringComparison.Ordinal));
        box.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();
        return (window, view, box);
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CutTextTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
