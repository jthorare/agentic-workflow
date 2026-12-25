using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card's replies on the phone (issue 6633): the answer to "Take back" comes into view, and the reply box says what it is for.</summary>
public sealed partial class LargestTextScrollTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(1.5, false)]
    [InlineData(1.5, true)]
    [InlineData(Largest, false)]
    [InlineData(Largest, true)]
    public Task The_answer_to_Take_back_is_in_view(double text, bool open) => OnUi(text, () =>
    {
        var (window, view) = Open("6n-card-reply-others", open);
        var button = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Take back", StringComparison.Ordinal));
        button.BringIntoView();
        Settle();
        // why: a finger meets what was drawn last, which one frame after a scroll is not yet the new place
        Settle();
        var around = button.GetVisualAncestors().OfType<ScrollViewer>().ToList();
        var before = around.ConvertAll(static s => s.Offset.Y);

        Click(window, button);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-take-back-{(open ? "open" : "closed")}-{text:0.##}"));

        var said = First(view, CardLabels.TookBack);
        var seen = Seen(said, window);
        Assert.True(seen.Height >= said.Bounds.Height - Edge, $"the answer shows {seen} of {Area(said, window)}");
        if (text <= 1)
        {
            Assert.Equal(before, around.ConvertAll(static s => s.Offset.Y));
        }

        window.Close();
    });

    [Fact]
    public Task Take_back_says_which_reply_it_takes_back() => OnUi(1, () =>
    {
        var (window, view) = Open("6n-card-reply-others", open: false);
        var button = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Take back", StringComparison.Ordinal));

        Assert.Equal("Take back: Rebase on main first", AutomationProperties.GetName(button));
        window.Close();
    });

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(1.5, false)]
    [InlineData(Largest, false)]
    [InlineData(Largest, true)]
    public Task The_reply_box_shows_its_hint_whole(double text, bool open) => OnUi(text, () =>
    {
        var (window, view) = Open("6p-card-reply-can-wait", open);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        box.BringIntoView();
        Settle();

        var hint = box.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && string.Equals(t.Text, box.PlaceholderText, StringComparison.Ordinal));
        List<TextLine> lines = [.. hint.TextLayout.TextLines];
        Assert.True(lines.Sum(static line => line.Length) >= hint.Text!.Length, $"words are left out of '{hint.Text}'");
        Assert.All(lines.SkipLast(1), line => Assert.Equal(' ', hint.Text[line.FirstTextSourceIndex + line.Length - 1]));
        var seen = Seen(hint, window);
        var high = lines.Sum(static line => line.Height);
        Assert.True(seen.Height >= high - Edge, string.Create(CultureInfo.InvariantCulture, $"the hint shows {seen}, its lines are {high} high"));

        var send = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Send", StringComparison.Ordinal));
        var at = Area(send, window);
        Assert.True(send.Bounds.Height >= Reach && at.Left >= 0 && at.Right <= window.Width + Edge, $"Send is at {at}");
        window.Close();
    });

    private static void Click(Window window, Control control)
    {
        var at = Seen(control, window).Center;
        Assert.True(Finds(window, at, control), $"a finger at {at} finds {window.InputHitTest(at)} and not the button at {Area(control, window)}");
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle();
        Settle();
    }
}
