using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Theme;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Icons;
using static Aw.Sindri.Ui.Controls.Tests.Views.ButtonProbe;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>The three kinds of button (#6076): each in each state, its contrast, its name and its key hint.</summary>
[Lane(TestLane.Integration)]
public sealed class ButtonKindTests
{
    // The surfaces a button sits on: what shows through a clear fill.
    private static readonly string[] _surfaces = [.. new[] { "Canvas", "Surface1", "Surface2", "Surface3", "Surface4" }.Select(TokenFile.Load().Color)];

    [Theory]
    [InlineData("main", "#5e6ad2", "#535fc6", "#4c57be", "#ffffff")]
    [InlineData("main danger", "#c93c3c", "#b83232", "#a82c2c", "#ffffff")]
    [InlineData("plain", "#001c1d20", "#222326", "#2c2d30", "#f7f8f8")]
    [InlineData("icon", "#001c1d20", "#222326", "#2c2d30", "#8a8f98")]
    public async Task Each_kind_has_its_fill_and_ink_in_each_state(string kind, string rest, string hover, string pressed, string ink) => await OnUi(() =>
    {
        var (_, button) = Show(new Button { Content = "Save" }, kind);
        var pseudo = (IPseudoClasses)button.Classes;
        var presenter = Part<ContentPresenter>(button, "PART_ContentPresenter");

        Assert.Equal(Color.Parse(rest), Fill(button));
        Assert.Equal(Color.Parse(ink), Ink(button));
        Assert.Null(presenter.Background);
        pseudo.Set(":pointerover", value: true);
        Assert.Equal(Color.Parse(hover), Fill(button));
        Assert.Null(presenter.Background);
        pseudo.Set(":pressed", value: true);
        Assert.Equal(Color.Parse(pressed), Fill(button));
        Assert.Null(presenter.Background);
        pseudo.Set(":pressed", value: false);
        pseudo.Set(":pointerover", value: false);
        button.IsEnabled = false;
        Assert.Equal(Color.Parse("#74787f"), Ink(button));
        Assert.Null(presenter.Background);
        if (!string.Equals(kind, "icon", StringComparison.Ordinal))
        {
            Assert.Equal(Color.Parse("#141517"), Fill(button));
            Assert.Equal(Color.Parse("#0fffffff"), Solid(Part<Border>(button, "PART_Face").BorderBrush));
        }

        button.IsEnabled = true;
        Assert.True(button.Focus(NavigationMethod.Tab));
        Assert.NotNull(button.FocusAdorner);
        return true;
    });

    [Theory]
    [InlineData("main", 1.0)]
    [InlineData("main", 1.3)]
    [InlineData("plain", 1.0)]
    [InlineData("plain", 1.3)]
    [InlineData("icon", 1.0)]
    [InlineData("icon", 1.3)]
    public async Task The_height_is_28_at_least_and_no_word_is_cut(string kind, double scale) => await OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        TextScale.Apply(resources, scale);
        try
        {
            var (_, button) = Show(new Button { Content = "Save" }, kind);

            Assert.True(button.Bounds.Height >= 28, string.Create(CultureInfo.InvariantCulture, $"{kind} is {button.Bounds.Height} high"));
            Assert.True(button.Bounds.Height >= Words(button).Bounds.Height + 2, "the words are cut");
                return true;
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }
    });

    [Theory]
    [InlineData("main")]
    [InlineData("main danger")]
    [InlineData("plain")]
    [InlineData("icon")]
    public async Task Words_and_key_hint_reach_AA_at_rest_hover_press_and_busy(string kind) => await OnUi(() =>
    {
        var button = new BusyButton { Content = "Save" };
        BusyButton.SetKeyHint(button, "Enter");
        _ = Show(button, kind);
        var pseudo = (IPseudoClasses)button.Classes;

        AssertReadable(button, "rest");
        pseudo.Set(":pointerover", value: true);
        AssertReadable(button, "pointer over");
        pseudo.Set(":pressed", value: true);
        AssertReadable(button, "pressed");
        pseudo.Set(":pressed", value: false);
        pseudo.Set(":pointerover", value: false);
        button.IsBusy = true;

        // Only an icon button gives its mark's place to the spinner: a main or plain button keeps its words.
        Assert.Equal(string.Equals(kind, "icon", StringComparison.Ordinal) ? 0.0 : 1.0, Part<StackPanel>(button, "PART_Words").Opacity);
        AssertReadable(button, "busy");
        return true;
    });

    [Fact]
    public async Task A_key_hint_is_a_kbd_after_the_words_and_an_empty_one_is_not_shown() => await OnUi(() =>
    {
        var button = new Button { Content = "Send" };
        BusyButton.SetKeyHint(button, "Enter");
        _ = Show(button, "main");
        var keys = Part<TextBlock>(button, "PART_Keys");

        Assert.True(keys.IsVisible);
        Assert.Equal("Enter", keys.Text);
        Assert.Contains("kbd", keys.Classes, StringComparer.Ordinal);
        Assert.Contains("JetBrains Mono", keys.FontFamily.ToString(), StringComparison.Ordinal);
        BusyButton.SetKeyHint(button, string.Empty);
        Assert.False(keys.IsVisible);
        return true;
    });

    [Fact]
    public async Task A_screen_reader_gets_the_key_from_the_help_text_and_the_accelerator_key() => await OnUi(() =>
    {
        var button = new Button { Content = "Send" };
        BusyButton.SetKeyHint(button, "Enter");

        Assert.Equal("Key Enter", AutomationProperties.GetHelpText(button));
        Assert.Equal("Enter", AutomationProperties.GetAcceleratorKey(button));
        ToolTip.SetTip(button, "Send the answer");
        Assert.Equal("Send the answer (Key Enter)", AutomationProperties.GetHelpText(button));
        BusyButton.SetKeyHint(button, value: null);
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetHelpText(button)));
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetAcceleratorKey(button)));
        AutomationProperties.SetHelpText(button, "Mine");
        BusyButton.SetKeyHint(button, "Enter");
        Assert.Equal("Mine", AutomationProperties.GetHelpText(button));
        BusyButton.SetKeyHint(button, value: null);
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetAcceleratorKey(button)));
        AutomationProperties.SetAcceleratorKey(button, "Ctrl+Enter");
        BusyButton.SetKeyHint(button, "Enter");
        Assert.Equal("Ctrl+Enter", AutomationProperties.GetAcceleratorKey(button));
        BusyButton.SetKeyHint(button, value: null);
        Assert.Equal("Ctrl+Enter", AutomationProperties.GetAcceleratorKey(button));
        return true;
    });

    [Theory]
    [InlineData("main")]
    [InlineData("plain")]
    [InlineData("icon")]
    public async Task A_button_with_a_TextBlock_inside_is_read_by_its_words(string kind) => await OnUi(() =>
    {
        var (_, button) = Show(new Button { Content = new TextBlock { Text = "Save" } }, kind);

        Assert.Equal("Save", Name(button));
        return true;
    });

    private static void AssertReadable(Button button, string state)
    {
        var fill = Fill(button);
        var backs = fill.A == 0 ? _surfaces : [Hex(fill)];
        if (Part<StackPanel>(button, "PART_Words").Opacity == 0)
        {
            // A busy icon button shows the spinner in the mark's place: a graphic, so 3:1.
            var spinner = Hex(Solid(Part<StateIcon>(button, "PART_Spinner").Foreground));
            Assert.All(backs, back => Assert.True(Wcag.Contrast(spinner, back) >= 3, $"the spinner is under 3:1 on {back}, {state}"));
            return;
        }

        foreach (var text in button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible))
        {
            Assert.All(text.GetVisualAncestors().Prepend(text), v => Assert.Equal(1.0, v.Opacity));
            foreach (var back in backs)
            {
                var ratio = Wcag.Contrast(Hex(Solid(text.Foreground)), back);
                Assert.True(ratio >= 4.5, string.Create(CultureInfo.InvariantCulture, $"{text.Text} is {ratio:0.00}:1 on {back}, {state}"));
            }
        }
    }
}
