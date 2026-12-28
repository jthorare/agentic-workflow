using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A finger that copies from the chat (issue 6679).</summary>
public sealed partial class LargestTextScrollTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, Largest)]
    [InlineData(true, 1)]
    [InlineData(true, Largest)]
    public Task A_double_tap_offers_to_copy_the_word(bool open, double text) => OnUiAsync(text, async () =>
    {
        var (window, _, words, at) = Words(open);

        Drag(window, at, []);
        Drag(window, at, []);

        await CopiesTheWord(window, words);
        window.Close();
    });

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, Largest)]
    [InlineData(true, 1)]
    [InlineData(true, Largest)]
    public Task A_long_press_selects_the_word_and_copies_it(bool open, double text) => OnUiAsync(text, async () =>
    {
        var (window, _, words, at) = Words(open);

        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();

        await CopiesTheWord(window, words);
        window.Close();
    });

    // why: a finger is not still, and what it holds must not change under it
    [Fact]
    public Task A_finger_that_stirs_after_a_long_press_keeps_the_word() => OnUiAsync(1, async () =>
    {
        var (window, _, words, at) = Words();

        var finger = await Hold(window, at);
        var word = words.SelectedText;
        window.TouchMove(finger, at + new Vector(2, 1));
        window.TouchMove(finger, at + new Vector(40, 2));
        window.TouchEnd(finger, at + new Vector(40, 2));
        Settle();

        Assert.NotEmpty(word);
        Assert.Equal(word, words.SelectedText);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_long_press_beside_the_words_copies_the_whole_message(double text) => OnUiAsync(text, async () =>
    {
        var (window, _, words, _) = Words();
        var message = words.GetVisualAncestors().OfType<StackPanel>().First(static p => p.Classes.Contains("message"));
        var time = message.Children.OfType<TextBlock>().First();
        time.Background = Avalonia.Media.Brushes.Transparent;
        time.BringIntoView();
        Settle();
        var at = time.TranslatePoint(new Point(time.Bounds.Width / 2, time.Bounds.Height / 2), window)!.Value;

        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();
        await Press(Copy(window));

        Assert.Equal(((MateBubble)words.DataContext!).Text, await window.Clipboard!.TryGetTextAsync());
        window.Close();
    });

    [Fact]
    public Task Copy_follows_the_word_when_the_chat_moves() => OnUiAsync(1, async () =>
    {
        var (window, _, words, at) = Words();
        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();
        var before = At(window, words);

        window.Height -= 60;
        Settle();
        Settle();

        Assert.NotEqual(before, At(window, words));
        AssertByTheWord(window, words, Copy(window));
        window.Close();
    });

    [Fact]
    public Task A_long_press_on_another_message_leaves_one_selection() => OnUiAsync(1, async () =>
    {
        var (window, view, words, at) = Words(open: true);
        var other = view.GetVisualDescendants().OfType<SelectableTextBlock>().Where(static t => t.IsEffectivelyVisible).Reverse().Skip(1).First();
        other.Background = Avalonia.Media.Brushes.Transparent;
        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();
        Assert.NotEmpty(words.SelectedText);

        // a tap elsewhere closes the menu
        Drag(window, new Point(4, 4), []);
        Assert.Empty(words.SelectedText);

        var there = At(window, other);
        finger = await Hold(window, there);
        window.TouchEnd(finger, there);
        Settle();

        Assert.NotEmpty(other.SelectedText);
        Assert.Empty(words.SelectedText);
        window.Close();
    });

    [Theory]
    [InlineData("cafe\u0301")]
    [InlineData("\u0939\u093F\u0928\u094D\u0926\u0940")]
    [InlineData("\u0E17\u0E35\u0E48\u0E19\u0E35\u0E48")]
    public Task A_word_keeps_its_combining_marks(string word) => OnUiAsync(1, async () =>
    {
        var (window, _, words, _) = Words();
        words.Text = word + " ok";
        Settle();
        var at = At(window, words);

        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();

        Assert.Equal(word, words.SelectedText);
        window.Close();
    });

    // A point near the start of the last line.
    private static Point At(Window window, SelectableTextBlock words) => words.TranslatePoint(new Point(12, words.Bounds.Height - 8), window)!.Value;

    private static void AssertByTheWord(Window window, SelectableTextBlock words, MenuItem copy)
    {
        var box = words.TextLayout.HitTestTextRange(Math.Min(words.SelectionStart, words.SelectionEnd), words.SelectedText.Length).First();
        var corner = copy.TranslatePoint(default, window)!.Value;
        var (top, bottom) = (words.TranslatePoint(box.TopLeft, window)!.Value.Y, words.TranslatePoint(box.BottomLeft, window)!.Value.Y);
        var gap = Math.Min(Math.Abs(top - (corner.Y + copy.Bounds.Height)), Math.Abs(corner.Y - bottom));
        Assert.True(gap <= 24, string.Create(CultureInfo.InvariantCulture, $"Copy is {gap} from the word"));
    }

    // why: the first of two taps gave the words the focus, which scrolled them, and the second tap read another word
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_double_tap_at_the_largest_text_takes_the_word_under_the_finger(bool open) => OnUiAsync(Largest, async () =>
    {
        var (window, view) = Open("9-mate", open);
        var words = view.GetVisualDescendants().OfType<SelectableTextBlock>().Last(static t => t.IsEffectivelyVisible);
        words.Background = Avalonia.Media.Brushes.Transparent;
        Settle();
        var chat = words.FindAncestorOfType<ScrollViewer>()!;
        // why: at this size the chat shows a few lines and cuts the word's line at its top, so the finger takes the part that shows
        var at = On(window, words, "checks");
        at = at.WithY(Math.Max(at.Y, chat.TranslatePoint(default, window)!.Value.Y + 3));
        var before = chat.Offset;

        Drag(window, at, []);
        Drag(window, at, []);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(("checks", before), (words.SelectedText, chat.Offset));
        window.Close();
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task With_the_keyboard_up_the_word_is_copied_and_nothing_moves(bool open, bool twice) => OnUiAsync(1, async () =>
    {
        var (window, view, words, _) = Words(open, "9-mate");
        var box = Type(window, view);
        words.BringIntoView();
        Settle();
        Settle();
        var at = At(window, words);

        if (twice)
        {
            Drag(window, at, []);
            Drag(window, at, []);
        }
        else
        {
            var finger = await Hold(window, at);
            window.TouchEnd(finger, at);
            Settle();
        }

        Assert.Same(box, window.FocusManager.GetFocusedElement());
        Assert.Equal(at, At(window, words));
        await CopiesTheWord(window, words);
        Assert.Same(box, window.FocusManager.GetFocusedElement());
        Assert.Equal("half a thought", box.Text);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task One_tap_on_words_still_puts_the_keyboard_away(bool open) => OnUiAsync(1, async () =>
    {
        var (window, view, words, _) = Words(open, "9-mate");
        var box = Type(window, view);
        words.BringIntoView();
        Settle();

        Drag(window, At(window, words), []);
        await Task.Delay(900, TestContext.Current.CancellationToken);
        Settle();

        Assert.False(box.IsFocused);
        Assert.Equal("half a thought", box.Text);
        window.Close();
    });

    [Theory]
    [InlineData("copy", false)]
    [InlineData("scroll", true)]
    [InlineData("title", true)]
    [InlineData("time", false)]
    public Task The_old_highlight_goes_out(string after, bool dragged) => OnUiAsync(1, async () =>
    {
        var (window, view, words, at) = Words(open: true);
        await Light(window, at, dragged);
        Assert.NotEmpty(words.SelectedText);

        await Then(after, window, view, words);
        Settle();

        Assert.Empty(words.SelectedText);
        window.Close();
    });

    private static async Task Light(Window window, Point at, bool dragged)
    {
        if (dragged)
        {
            Drag(window, at, [new(30, 0), new(60, 1), new(90, 1)]);
            return;
        }

        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        Settle();
    }

    // What a person does next.
    private static async Task Then(string after, Window window, PhoneView view, SelectableTextBlock words)
    {
        switch (after)
        {
            case "copy":
                await Press(Copy(window));
                break;
            case "scroll":
                var above = words.FindAncestorOfType<ScrollViewer>()!.TranslatePoint(new Point(4, 40), window)!.Value;
                Drag(window, above, [new(0, 18), new(0, 70), new(0, 120)]);
                break;
            case "title":
                var title = view.GetVisualDescendants().OfType<TextBlock>().First(static t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title"));
                Drag(window, title.TranslatePoint(new Point(4, 4), window)!.Value, []);
                break;
            default:
                var other = view.GetVisualDescendants().OfType<SelectableTextBlock>().Where(static t => t.IsEffectivelyVisible).Reverse().Skip(1).First();
                var time = other.GetVisualAncestors().OfType<StackPanel>().First(static p => p.Classes.Contains("message")).Children.OfType<TextBlock>().First();
                time.Background = Avalonia.Media.Brushes.Transparent;
                Drag(window, new Point(4, 4), []);
                await Light(window, time.TranslatePoint(new Point(time.Bounds.Width / 2, time.Bounds.Height / 2), window)!.Value, dragged: false);
                break;
        }
    }

    // why: there is no room for the menu above, so it opens below, and it must not open under the finger that is still down
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_long_press_at_the_top_copies_nothing_when_the_finger_lifts(bool onWord) => OnUiAsync(1, async () =>
    {
        var (window, words) = ChatAtTheTop();
        var bubble = words.GetVisualAncestors().OfType<Border>().First(static b => b.Classes.Contains("bubble"));
        var line = words.TranslatePoint(new Point(12, 10), window)!.Value;
        var at = onWord ? line : new Point(bubble.TranslatePoint(new Point(4, 0), window)!.Value.X, line.Y);
        await window.Clipboard!.SetTextAsync("before");

        var finger = await Hold(window, at);
        window.TouchEnd(finger, at);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Settle();

        var copy = Copy(window);
        Assert.True(copy.TranslatePoint(default, window)!.Value.Y > at.Y, "the menu did not flip below the finger");
        Assert.Equal("before", await window.Clipboard!.TryGetTextAsync());
        window.Close();
    });

    // The chat alone, so that it begins at the window's top, with its first message's bubble against that edge.
    private static (Window Window, SelectableTextBlock Words) ChatAtTheTop()
    {
        var (first, view) = Open("9-mate", open: false);
        var chat = view.GetVisualDescendants().OfType<MateChatView>().Single().DataContext;
        first.Close();
        var alone = new MateChatView { DataContext = chat };
        var window = new Window { Width = 381, Height = 300, Content = alone };
        window.Show();
        Settle();
        var words = alone.GetVisualDescendants().OfType<SelectableTextBlock>().First();
        words.Background = Avalonia.Media.Brushes.Transparent;
        var bubble = words.GetVisualAncestors().OfType<Border>().First(static b => b.Classes.Contains("bubble"));
        var scroll = words.FindAncestorOfType<ScrollViewer>()!;
        scroll.Offset = new Vector(0, scroll.Offset.Y + bubble.TranslatePoint(default, window)!.Value.Y);
        Settle();
        Settle();
        return (window, words);
    }

    private static TextBox Type(Window window, PhoneView view)
    {
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static t => t.IsEffectivelyVisible);
        Assert.True(box.Focus());
        box.Text = "half a thought";
        view.Fit(default, window.Height * 0.4);
        Settle();
        return box;
    }

    // The middle of a word on the screen.
    private static Point On(Window window, SelectableTextBlock words, string word)
    {
        var box = words.TextLayout.HitTestTextRange(words.Text!.IndexOf(word, StringComparison.Ordinal), word.Length).First();
        return words.TranslatePoint(new Point(box.X + (box.Width / 4), box.Center.Y), window)!.Value;
    }

    private static async Task CopiesTheWord(Window window, SelectableTextBlock words)
    {
        var word = words.SelectedText;
        Assert.NotEmpty(word);
        Assert.DoesNotContain(word, char.IsWhiteSpace);
        var copy = Copy(window);
        Assert.True(copy.Bounds.Height >= 44, string.Create(CultureInfo.InvariantCulture, $"Copy is {copy.Bounds.Height} high"));
        var corner = copy.TranslatePoint(default, window)!.Value;
        Assert.True(new Rect(window.ClientSize).Contains(new Rect(corner, copy.Bounds.Size)), $"Copy is at {corner}, {copy.Bounds.Size} in {window.ClientSize}");
        AssertByTheWord(window, words, copy);

        await Press(copy);

        Assert.Equal(word, await window.Clipboard!.TryGetTextAsync());
    }

    private static MenuItem Copy(Window window) =>
        Assert.Single(window.GetVisualDescendants().OfType<MenuItem>(), static i => i.IsEffectivelyVisible && Equals(i.Header, "Copy"));

    private static async Task Press(MenuItem item)
    {
        var root = TopLevel.GetTopLevel(item)!;
        Fingers.Draw(Assert.IsType<Window>(root, exactMatch: false));
        var spot = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), root)!.Value;
        root.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        root.MouseUp(spot, MouseButton.Left);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Settle();
    }

    // A finger that stays down longer than a tap.
    private static async Task<IHeadlessTouchPointer> Hold(Window window, Point at)
    {
        Fingers.Draw(window);
        var finger = window.TouchBegin(at);
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Settle();
        return finger;
    }

    private static Task<bool> OnUiAsync(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargestTextScrollTests).Assembly).Dispatch(
        async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
