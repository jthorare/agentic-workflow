using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;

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

    private static async Task CopiesTheWord(Window window, SelectableTextBlock words)
    {
        var word = words.SelectedText;
        Assert.NotEmpty(word);
        Assert.DoesNotContain(word, char.IsWhiteSpace);
        var copy = Copy(window);
        Assert.True(copy.Bounds.Height >= 44, string.Create(CultureInfo.InvariantCulture, $"Copy is {copy.Bounds.Height} high"));
        var corner = copy.TranslatePoint(default, window)!.Value;
        Assert.True(new Rect(window.ClientSize).Contains(new Rect(corner, copy.Bounds.Size)), $"Copy is at {corner}, {copy.Bounds.Size} in {window.ClientSize}");
        var start = Math.Min(words.SelectionStart, words.SelectionEnd);
        var box = words.TextLayout.HitTestTextRange(start, word.Length).First();
        var (top, bottom) = (words.TranslatePoint(box.TopLeft, window)!.Value.Y, words.TranslatePoint(box.BottomLeft, window)!.Value.Y);
        var gap = Math.Min(Math.Abs(top - (corner.Y + copy.Bounds.Height)), Math.Abs(corner.Y - bottom));
        Assert.True(gap <= 24, string.Create(CultureInfo.InvariantCulture, $"Copy is {gap} from the word"));

        await Press(copy);

        Assert.Equal(word, await window.Clipboard!.TryGetTextAsync());
    }

    private static MenuItem Copy(Window window) =>
        Assert.Single(window.GetVisualDescendants().OfType<MenuItem>(), static i => i.IsEffectivelyVisible && Equals(i.Header, "Copy"));

    private static async Task Press(MenuItem item)
    {
        var root = TopLevel.GetTopLevel(item)!;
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
