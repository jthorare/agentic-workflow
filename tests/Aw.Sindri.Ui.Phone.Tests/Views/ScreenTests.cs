using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every screen at the sizes the owner's iPhone Duo gives it: it draws, it fits, and a finger and a screen reader find every control.</summary>
[Trait("Lane", "integration")]
public sealed class ScreenTests
{
    private const double Finger = 44;

    // The height a keyboard leaves in the typing tests.
    private const double Left = 180;
    private const double Column = 600;

    // The Duo's screens in points, without the 85 on the right that iOS keeps for the time and the battery. "narrow" is the smallest iPhone width.
    private static readonly Dictionary<string, Size> _poses = new(StringComparer.Ordinal)
    {
        ["narrow"] = new(375, 667),
        ["duo-closed"] = new(381, 678),
        ["duo-open"] = new(866, 669),
        ["duo-open-upright"] = new(585, 951),
    };

    public static TheoryData<string> Names => [.. PhoneFixtures.Names];

    public static MatrixTheoryData<string, string, double, bool> Screens => new(PhoneFixtures.Names, _poses.Keys, [1, 1.5], [false, true]);

    public static MatrixTheoryData<string, double, bool> SiriSizes => new(_poses.Keys, [1, 1.5], [false, true]);

    [Theory]
    [MemberData(nameof(SiriSizes))]
    public Task Siri_phrases_fit_and_stay_tappable_in_both_themes(string pose, double scale, bool light) => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, scale);
        var window = Open("L4-siri-shortcuts", pose);
        try
        {
            window.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Check(window);
            var sheet = Assert.Single(window.GetVisualDescendants().OfType<SiriShortcutsSheet>());
            var buttons = sheet.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.TemplatedParent is null).ToList();
            _ = Assert.Single(buttons, static b => string.Equals(b.Content as string, "Back", StringComparison.Ordinal));
            Assert.Equal(6, buttons.Count(static b => b.Classes.Contains("row")));
        }
        finally
        {
            window.Close();
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [MemberData(nameof(Screens))]
    public Task A_screen_fits_the_phone_and_its_controls_are_named_and_big_enough(string name, string pose, double scale, bool light) => OnUi(() =>
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        Window? window = null;
        try
        {
            app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
            PhoneTextScale.Apply(app.Resources, scale);
            window = Open(name, pose);
            Assert.Equal(app.RequestedThemeVariant, window.ActualThemeVariant);
            Check(window);
            Settle();
            var frame = $"phone-{(light ? "light-" : "")}{(scale > 1 ? "large-" : "")}{pose}-{name}";
            FrameFile.Save(window, frame);
            if (string.Equals(name, "6-home", StringComparison.Ordinal) && !string.Equals(pose, "duo-open", StringComparison.Ordinal))
            {
                CheckMore(window, frame);
            }
        }
        finally
        {
            window?.Close();
            PhoneTextScale.Apply(app.Resources, 1);
            app.RequestedThemeVariant = previous;
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task Move_to_needs_no_scrolling_on_the_closed_phone_under_the_longest_title(double text) => OnUi(() =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var window = Open("6j-card-longest-title");
            var move = Assert.Single(window.GetVisualDescendants().OfType<Expander>(), static e => e.IsEffectivelyVisible);
            var side = move.FindAncestorOfType<ScrollViewer>()!;
            Assert.InRange(move.TranslatePoint(default, side)!.Value.Y + move.Bounds.Height, 44, side.Bounds.Height);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Fact]
    public Task Move_to_looks_like_a_button() => OnUi(() =>
    {
        var window = Open("6c-card");
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible).ToList();
        var move = Assert.Single(buttons.OfType<ToggleButton>());
        var other = Assert.Single(buttons, static b => string.Equals(b.Content as string, "Open terminal", StringComparison.Ordinal));

        Assert.Equal((Colour(other.Background), Colour(other.BorderBrush)), (Colour(move.Background), Colour(move.BorderBrush)));
        window.Close();
    });

    [Theory]
    [InlineData("3-fingerprint", "It matches: trust this computer")]
    [InlineData("3b-fingerprint-changed", "Doesn't match: stop")]
    [InlineData("5.11b-use-new-install", "Don't connect")]
    public Task The_safe_answer_is_the_filled_button_and_comes_first(string name, string first) => OnUi(() =>
    {
        var window = Open(name);
        var answers = window.GetVisualDescendants().OfType<Button>().Where(static b => b is { IsEffectivelyVisible: true, Content: string } && b.FindAncestorOfType<ScrollViewer>() is not null).ToList();
        Assert.Equal(2, answers.Count);
        Assert.Equal(first, answers[0].Content);
        Assert.Equal([true, false], answers.Select(static b => b.Classes.Contains("primary")));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Names))]
    public Task An_open_duo_shows_a_column_and_only_home_takes_the_whole_width(string name) => OnUi(() =>
    {
        var window = Open(name, "duo-open");
        var screen = window.GetVisualDescendants().OfType<UserControl>().Single(static c => c.FindAncestorOfType<UserControl>() is PhoneView);
        Assert.Equal(screen is HomeView ? _poses["duo-open"].Width : Column, screen.Bounds.Width);
        window.Close();
    });

    [Fact]
    public Task The_safe_area_is_kept_clear_once_by_this_view_and_not_by_avalonia_too() => OnUi(static () =>
        Assert.False(TopLevel.GetAutoSafeAreaPadding(new PhoneView())));

    [Theory]
    [InlineData("duo-closed")]
    [InlineData("duo-open")]
    public Task A_keyboard_that_went_away_gives_the_space_back(string pose) => OnUi(() =>
    {
        // why: iOS gives the keyboard's size also as it goes away
        var (width, height) = _poses[pose];
        var keyboard = new Rect(0, height * 0.6, width, height * 0.4);
        var below = new Rect(0, height, width, height * 0.4);
        var edges = new Thickness(0, 0, 85, 34);
        var view = new PhoneView();

        view.Fit(edges, PhoneView.Covered(InputPaneState.Open, keyboard, height));
        Assert.Equal(height * 0.4, view.Slot.Margin.Bottom, precision: 3);

        // iOS calls a keyboard open and puts it below the screen after a fold, when a hardware keyboard is in use.
        view.Fit(edges, PhoneView.Covered(InputPaneState.Open, below, height));
        Assert.Equal(edges, view.Slot.Margin);
        view.Fit(edges, PhoneView.Covered(InputPaneState.Closed, keyboard, height));
        Assert.Equal(edges, view.Slot.Margin);
        Assert.Equal(0, PhoneView.Covered(state: null, keyboard, height));
    });

    // On the Duo a keyboard of 40% leaves these two boxes clear without any scrolling. So the keyboard here leaves less than they need, to put them under it.
    [Theory]
    [InlineData("duo-closed", "Host")]
    [InlineData("duo-closed", "Port")]
    [InlineData("duo-open", "Host")]
    [InlineData("duo-open", "Port")]
    public Task The_box_being_typed_in_stays_above_the_keyboard(string pose, string box) => OnUi(() =>
    {
        var (width, height) = _poses[pose];
        var (window, view) = OpenForm(width, height);
        var typing = Box(view, box);
        Assert.True(typing.Focus());
        Dispatcher.UIThread.RunJobs();

        Assert.True(typing.TranslatePoint(default, window)!.Value.Y + typing.Bounds.Height > Left);
        view.Fit(default, height - Left);
        Dispatcher.UIThread.RunJobs();

        AssertAbove(typing, window, Left);
        window.Close();
    });

    [Theory]
    [InlineData("duo-closed")]
    [InlineData("duo-open")]
    public Task The_screen_follows_the_focus_to_the_next_box(string pose) => OnUi(() =>
    {
        var (width, height) = _poses[pose];
        var (window, view) = OpenForm(width, height);
        Assert.True(Box(view, "Host").Focus());
        view.Fit(default, height - Left);
        Dispatcher.UIThread.RunJobs();

        var next = Box(view, "Port");
        Assert.True(next.Focus(NavigationMethod.Tab));
        Dispatcher.UIThread.RunJobs();

        AssertAbove(next, window, Left);
        window.Close();
    });

    private static Color? Colour(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

    private static (Window Window, PhoneView View) OpenForm(double width, double height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("2-add-computer");
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static TextBox Box(PhoneView view, string name) =>
        view.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    private static void AssertAbove(TextBox box, Window window, double edge)
    {
        var top = box.TranslatePoint(default, window)!.Value.Y;
        Assert.True(top >= 0 && top + box.Bounds.Height <= edge, string.Create(CultureInfo.InvariantCulture, $"the box is at {top} to {top + box.Bounds.Height}, and the keyboard starts at {edge}"));
    }

    // why: the chevron of a closed Expander turns as the screen loads, and a picture taken at once has it mid-turn
    private static void Settle()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal))
        {
            return;
        }

        var from = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromMilliseconds(250))
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static Window Open(string name, string pose = "duo-closed")
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = _poses[pose].Width, Height = _poses[pose].Height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void CheckMore(Window window, string frame)
    {
        var more = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "More", StringComparison.Ordinal));
        Assert.True(more.IsEffectivelyVisible);
        more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Assert.Single(window.GetVisualDescendants().OfType<ModalSheetHost>()).IsEffectivelyVisible);
        Check(window);
        Settle();
        FrameFile.Save(window, frame + "-more");
    }

    private static void Check(Window window)
    {
        var shown = window.GetVisualDescendants().OfType<Control>().Where(static c => c.IsEffectivelyVisible).ToList();
        Assert.Contains(shown, static c => c is TextBlock { Text.Length: > 0 });
        foreach (var text in shown.OfType<TextBlock>().Where(static t => t.TextTrimming == TextTrimming.None))
        {
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5 && text.TextLayout.Height <= text.Bounds.Height + 0.5, $"'{text.Text}' is cut: it needs {text.TextLayout.Width.ToString(CultureInfo.InvariantCulture)} and has {text.Bounds}");
        }

        foreach (var card in shown.OfType<Border>().Where(static b => b.Classes.Contains("phone-card")))
        {
            Assert.True(card.GetVisualDescendants().OfType<TextBlock>().Any(static t => t is { IsEffectivelyVisible: true, Text.Length: > 0 }), $"an empty card shows at {card.TranslatePoint(default, window)}");
        }

        CheckTargets(window, shown);
    }

    private static void CheckTargets(Window window, List<Control> shown)
    {
        foreach (var control in shown.Where(static c => c is Button or TextBox or ToggleSwitch && c.TemplatedParent is null))
        {
            var at = control.TranslatePoint(default, window) ?? default;
            Assert.True(Swiped(control) || (at.X >= 0 && at.X + control.Bounds.Width <= window.Width + 0.5), $"{control} is cut at the side: {at} {control.Bounds}");
            Assert.True(control.Bounds.Width >= Finger && control.Bounds.Height >= Finger, $"{control} is {control.Bounds} ({AutomationProperties.GetName(control)})");
            Assert.False(string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(control).GetName()), $"{control} has no name");
        }
    }

    // A scrollable key, a column's pill and a board's column can cross the viewport edge. Its full touch target still has to fit a finger.
    private static bool Swiped(Control control) => (control.FindAncestorOfType<KeyRow>() is { } row && row.Extent.Width > row.Viewport.Width + 0.5)
        || control.FindAncestorOfType<BoardKanbanView>() is not null
        || control.GetVisualAncestors().OfType<ScrollViewer>().Any(static s => s.Classes.Contains("strip"));

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
