using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card's reply box and its Send with the keyboard up (issue 6651).</summary>
public sealed partial class LargestTextScrollTests
{
    // why: what the keyboard covered of the closed phone in the simulator
    private const double SeenKeyboard = 305;

    // why: about four tenths of the inner screen's 669 points
    private const double OpenKeyboard = 268;
    private const string Short = "abc def";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_typed_card_reply_and_its_whole_Send_are_above_the_keyboard(bool open) => OnUi(Largest, () =>
    {
        var keyboard = open ? OpenKeyboard : SeenKeyboard;
        var (window, view, box) = TypeIn("6p-card-reply-can-wait", open, keyboard);

        box.Text = Short;
        Settle();
        Settle();
        FrameFile.Save(window, $"phone-card-reply-keyboard-{(open ? "open" : "closed")}");

        AssertAbove(box, window, keyboard);
        AssertAbove(view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Send", StringComparison.Ordinal)), window, keyboard);
        window.Close();
    });

    // Where the box and Send don't fit, the typed line wins.
    [Fact]
    public Task A_long_card_reply_stays_above_the_keyboard() => OnUi(Largest, () =>
    {
        var (window, _, box) = TypeIn("6p-card-reply-can-wait", open: false, SeenKeyboard);

        box.Text = "Rebase on main first, then run the tests again and tell me what failed.";
        box.CaretIndex = box.Text.Length;
        Settle();
        Settle();

        AssertAbove(box, window, SeenKeyboard);
        window.Close();
    });

    // why: at the normal size there is room for the computer's row, and it stays
    [Theory]
    [InlineData(1, true)]
    [InlineData(Largest, false)]
    public Task The_computers_row_goes_for_a_card_reply_only_when_Send_is_under_the_box(double text, bool shows) => OnUi(text, () =>
    {
        var (window, view, _) = TypeIn("6p-card-reply-can-wait", open: false, SeenKeyboard);

        Assert.Equal(shows, view.GetVisualDescendants().OfType<Button>().Any(static b => b.Classes.Contains("computer") && b.IsEffectivelyVisible));
        view.Fit(default, 0);
        Settle();
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(), static b => b.Classes.Contains("computer") && b.IsEffectivelyVisible);
        window.Close();
    });

    // The screen's box with the focus and the keyboard up.
    private static (Window Window, PhoneView View, TextBox Box) TypeIn(string fixture, bool open, double keyboard)
    {
        var (window, view) = Open(fixture, open);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        Assert.True(box.Focus(), "the box did not take the focus");
        view.Fit(default, keyboard);
        Settle();
        Settle();
        return (window, view, box);
    }

    private static void AssertAbove(Control control, Window window, double keyboard)
    {
        var seen = Seen(control, window);
        var edge = window.Height - keyboard;
        Assert.True(
            seen.Height >= control.Bounds.Height - Edge && seen.Bottom <= edge + Edge,
            string.Create(CultureInfo.InvariantCulture, $"{AutomationProperties.GetName(control) ?? control.GetType().Name} shows {seen} of {Area(control, window)}, and the keyboard starts at {edge}"));
    }
}
