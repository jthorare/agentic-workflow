using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Small layout faults the Mac found on the Duo (issue 6035).</summary>
[Trait("Lane", "integration")]
public sealed class DuoLayoutTests
{
    private const double Closed = 381;
    private const double Open = 866;
    private static readonly int[] _widths = [375, 381, 585, 699, 700, 866, 381];

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task More_survives_cramped_layout_and_folding_keeps_the_secondary_tab(double text) => OnUi(text, () =>
    {
        var window = Show("8-live-wall", Closed);
        var phone = Assert.IsType<PhoneView>(window.Content);
        Assert.False(phone.Notice.IsVisible);
        var home = Assert.IsType<HomeViewModel>(phone.Slot.Content);
        var more = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "More", StringComparison.Ordinal));
        CheckWidths(window, home, more);
        phone.Classes.Add("cramped");
        Dispatcher.UIThread.RunJobs();
        Assert.True(more.IsEffectivelyVisible);
        more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var sheet = Assert.Single(window.GetVisualDescendants().OfType<ModalSheetHost>());
        Assert.True(sheet.IsEffectivelyVisible);
        FrameFile.Save(window, text > 1 ? "shell-more-large" : "shell-more");
        var usage = sheet.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "Usage", StringComparison.Ordinal));
        usage.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Usage", home.Tab);
        Assert.False(sheet.IsVisible);
        Assert.True(more.IsFocused);
        _ = phone.Classes.Remove("cramped");
        more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        window.Width = Open;
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsVisible);
        sheet.Dismiss();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), static b => b.IsFocused && b.Classes.Contains("tab") && b.Classes.Contains("on"));
        window.Close();
    });

    private static void CheckWidths(Window window, HomeViewModel home, Button more)
    {
        foreach (var width in _widths)
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var narrow = width < 700;
            Assert.Equal(narrow ? 5 : 7, window.GetVisualDescendants().OfType<Button>().Count(static b => b.IsEffectivelyVisible && b.Classes.Contains("tab")));
            Assert.Equal(narrow, more.IsEffectivelyVisible);
            Assert.Equal("Wall", home.Tab);
            if (narrow)
            {
                Assert.Contains("Wall selected", AutomationProperties.GetName(more), StringComparison.Ordinal);
                Assert.True(more.Bounds is { Width: >= 44, Height: >= 44 });
                var point = more.TranslatePoint(default, window)!.Value;
                Assert.InRange(point.X, 0, width - more.Bounds.Width + 0.5);
            }
        }
    }

    [Fact]
    public Task Modal_keeps_the_editor_on_disconnect_and_confirms_escape_before_restoring_focus() => OnUi(1, () =>
    {
        var window = Show("6-home", Closed);
        var home = Assert.IsType<HomeViewModel>(Assert.IsType<PhoneView>(window.Content).Slot.Content);
        var sheet = window.GetVisualDescendants().OfType<ModalSheetHost>().Single();
        var trigger = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "More", StringComparison.Ordinal));
        var box = new TextBox { Text = "keep this draft" };
        var discard = false;
        sheet.Present(trigger, "Edit", box, () => discard);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(sheet.GetVisualDescendants().OfType<TextBlock>(), static b => b.IsFocused);
        foreach (var modifiers in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
        {
            for (var i = 0; i < 5; i++)
            {
                window.KeyPress(Key.Tab, modifiers, PhysicalKey.Tab, keySymbol: null);
                window.KeyRelease(Key.Tab, modifiers, PhysicalKey.Tab, keySymbol: null);
                Assert.True(sheet.IsKeyboardFocusWithin);
            }
        }

        home.Follow(LinkState.Reconnecting(1));
        home.Follow(LinkState.Connected(7415));
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Assert.True(sheet.IsVisible);
        Assert.Equal("keep this draft", box.Text);
        discard = true;
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Assert.False(sheet.IsVisible);
        Assert.True(trigger.IsFocused);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task A_changed_question_that_is_not_picked_says_so_on_its_row_until_it_is_typed_in_again(double text) => OnUi(text, () =>
    {
        var window = Show("7e-needs-you-changed", Open);
        FrameFile.Save(window, "layout-changed-row-" + (text > 1 ? "large" : "normal"));
        var rows = Rows(window);
        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain("Check your answer", Said(rows[0]), StringComparer.Ordinal);
        Assert.Contains("Check your answer", Said(rows[1]), StringComparer.Ordinal);

        rows[1].Command!.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        box.Text += " first";
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("Check your answer", Said(Rows(window)[1]), StringComparer.Ordinal);
        window.Close();
    });

    // why: 255 characters are all Linear takes, so a title that long and ending in the middle of a sentence was cut there
    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Open, 2)]
    public Task A_title_cut_at_Linear_s_limit_ends_with_an_ellipsis(double width, int places) => OnUi(1, () =>
    {
        var window = Show("6j-card-longest-title", width);
        var titles = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Check every report", StringComparison.Ordinal) == true).ToList();

        Assert.Equal(places, titles.Count);
        Assert.All(titles, static t => Assert.EndsWith("every mo\u2026", t.Text, StringComparison.Ordinal));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.Text?.StartsWith("Dark mode", StringComparison.Ordinal) == true && t.Text.EndsWith('\u2026'));
        window.Close();
    });

    // why: a finger's 44 (.agents/rules/iphone-duo.md)
    [Theory]
    [InlineData("8-live-wall")]
    [InlineData("8b-live-wall-older")]
    [InlineData("8d-card-terminal")]
    [InlineData("9c-mate-terminal")]
    public Task Every_key_is_a_finger_wide_on_the_closed_phone(string name) => OnUi(1, () =>
    {
        var window = Show(name, Closed);
        FrameFile.Save(window, "layout-keys-" + name);
        var row = Assert.Single(window.GetVisualDescendants().OfType<KeyRow>(), static r => r.IsEffectivelyVisible);
        var widths = row.Keys.Select(static k => k.Bounds.Width).ToList();
        Assert.Equal(8, widths.Count);
        Assert.True(widths.Min() >= 44, "the keys are " + string.Join(", ", widths.Select(static w => w.ToString(CultureInfo.InvariantCulture))));
        Assert.True(row.Extent.Width <= row.Viewport.Width + 0.5, "a key is off the row");
        window.Close();
    });

    // why: the list's scroll bar lies over its right edge
    [Theory]
    [InlineData("6c-card")]
    [InlineData("6j-card-longest-title")]
    [InlineData("7-needs-you")]
    public Task The_list_s_scroll_bar_keeps_clear_of_the_card_beside_it(string name) => OnUi(1, () =>
    {
        var window = Show(name, Open);
        var row = Rows(window)[0];
        var list = row.FindAncestorOfType<ScrollViewer>()!;
        var card = window.GetVisualDescendants().OfType<Border>()
            .Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("phone-card"))
            .Min(b => b.TranslatePoint(default, window)!.Value.X);
        var edge = list.TranslatePoint(new Point(list.Bounds.Width, 0), window)!.Value.X;

        Assert.True(card - edge >= 8, string.Create(CultureInfo.InvariantCulture, $"the list ends at {edge} and the card starts at {card}"));
        window.Close();
    });

    // the screens the simulator opens to see the words over a terminal
    [Theory]
    [InlineData("8f-terminal-connecting", "Connecting\u2026")]
    [InlineData("8g-terminal-ended", "This session ended.")]
    [InlineData("8h-terminal-full-screen", "This program fills the screen. Scroll it on the computer.")]
    [InlineData("8i-terminal-view-only", "View only. Type into this one on the computer.")]
    public Task A_terminal_fixture_shows_its_words(string name, string words) => WallScreen.OnUi(1, async () =>
    {
        var window = Show(name, Closed);
        // why: a window left open after a failed assert keeps its terminal alive under the tests that follow
        try
        {
            for (var i = 0; i < 500 && !Shows(window, words); i++)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(2, TestContext.Current.CancellationToken);   // a worker thread reads the picture
            }

            FrameFile.Save(window, "layout-words-" + name);
            Assert.True(Shows(window, words), "the words don't show");
        }
        finally
        {
            window.Close();
        }
    });

    private static bool Shows(Window window, string words) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));

    private static List<Button> Rows(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row"))];

    private static List<string?> Said(Button row) =>
        [.. row.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text)];

    private static Window Show(string name, double width)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = width, Height = width > Closed ? 669 : 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DuoLayoutTests).Assembly).Dispatch(
        () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}
