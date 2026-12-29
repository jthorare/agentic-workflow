using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A text too long for its box loses its end, and a line under the box says so.</summary>
[Trait("Lane", "integration")]
public sealed partial class CutTextTests
{
    private const string Cut4000 = "The text was cut at 4,000 characters.";
    private const string Cut8000 = "The text was cut at 8,000 characters.";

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

    private static TextBlock[] Lines(Window window, string words) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal))];

    private static async Task Paste(Window window, TextBox box, string text)
    {
        await window.Clipboard!.SetTextAsync(text);
        box.CaretIndex = box.Text?.Length ?? 0;
        box.Paste();
        Dispatcher.UIThread.RunJobs();
    }

    // The page with its box empty, on the closed phone unless said otherwise.
    private static (Window Window, PhoneView View, TextBox Box) Open(string fixture, string name, double width = 381, double height = 678)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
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
