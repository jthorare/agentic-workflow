using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A finger on the chat's words: a scroll selects none of them (issue 6651).</summary>
public sealed partial class LargestTextScrollTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(Largest)]
    public Task A_drag_that_scrolls_the_chat_selects_no_text(double text) => OnUi(text, () =>
    {
        var (window, view, words, at) = Words();
        var chat = List(view, "9q-mate-start-with-chat");
        var before = chat.Offset.Y;

        // why: a finger does not go straight down, and its first points are too few to count as a scroll
        Drag(window, at, [new(6, 2), new(14, 4), new(18, 30), new(20, 70), new(22, 120)]);

        Assert.True(chat.Offset.Y < before, "the chat did not scroll");
        Assert.Empty(words.SelectedText);
        window.Close();
    });

    [Fact]
    public Task A_drag_along_a_line_selects_its_text() => OnUi(1, () =>
    {
        var (window, _, words, at) = Words();

        Drag(window, at, [new(30, 0), new(60, 1), new(90, 1)]);

        Assert.NotEmpty(words.SelectedText);
        window.Close();
    });

    [Fact]
    public Task A_double_tap_selects_a_word() => OnUi(1, () =>
    {
        var (window, _, words, at) = Words();

        Drag(window, at, []);
        Drag(window, at, []);

        Assert.NotEmpty(words.SelectedText);
        window.Close();
    });

    // The newest message's words, and a point near the start of its last line.
    private static (Window Window, PhoneView View, SelectableTextBlock Words, Point At) Words(bool open = false, string fixture = "9q-mate-start-with-chat")
    {
        var (window, view) = Open(fixture, open);
        var words = view.GetVisualDescendants().OfType<SelectableTextBlock>().Last(static t => t.IsEffectivelyVisible);
        // why: the phone finds a finger on text; the headless screen only on a background
        words.Background = Brushes.Transparent;
        words.BringIntoView();
        Settle();
        Settle();
        Fingers.Draw(window);
        var at = words.TranslatePoint(new Point(12, words.Bounds.Height - 8), window)!.Value;
        Assert.True(window.InputHitTest(at) == words, $"a finger at {at} finds {window.InputHitTest(at)}");
        return (window, view, words, at);
    }

    private static void Drag(Window window, Point from, Vector[] through)
    {
        var finger = window.TouchBegin(from);
        foreach (var step in through)
        {
            window.TouchMove(finger, from + step);
            Dispatcher.UIThread.RunJobs();
        }

        window.TouchEnd(finger, through.Length > 0 ? from + through[^1] : from);
        Settle();
    }
}
