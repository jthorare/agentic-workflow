using System.Diagnostics;
using System.Globalization;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Setup;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Sandbox;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.ViewModels.Setup;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Setup;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>#3362: Ctrl+, puts the keyboard cursor in the Settings filter box, and Esc in the box clears it.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SettingsFilterFramesTests : FrameHost
{
    [Fact]
    public Task Command_comma_focuses_the_filter_box_and_Escape_clears_it() => OnUi(async () =>
    {
        var (window, _) = await Connected();
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { });
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

        window.KeyPress(Key.OemComma, command, PhysicalKey.Comma, keySymbol: ",");
        await Until(window, () => Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Ctrl+, never put focus in the Settings filter box");

        settings.Filter = "motion";
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.Equal(string.Empty, settings.Filter);
        Assert.True(Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Esc moved focus out of the filter box");
    });

    // The page sits in a hidden slot until Settings is the current page: only then is it laid out and in the window's visual tree.
    private static (ShellWindow Window, SettingsViewModel Settings) PutSettings(ShellWindow window, ShellViewModel shell)
    {
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { });
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        shell.GoTo(PageId.Settings);
        Settle(window);
        return (window, settings);
    }

    [Fact]
    public Task After_Command_comma_the_title_is_not_under_the_top_bar() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        _ = PutSettings(window, shell);
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

        window.KeyPress(Key.OemComma, command, PhysicalKey.Comma, keySymbol: ",");
        await Until(window, () => Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Ctrl+, never put focus in the Settings filter box");

        var bar = Named<Control>(window, "TopBar");
        var barBottom = bar.TranslatePoint(new Point(0, bar.Bounds.Height), window)!.Value.Y;
        var titleTop = Named<TextBlock>(window, "TitleText").TranslatePoint(default, window)!.Value.Y;
        var page = Named<TextBlock>(window, "TitleText").FindAncestorOfType<ScrollViewer>()!;
        Assert.Equal(0, page.Offset.Y);
        Assert.True(titleTop >= barBottom - 0.5, string.Create(CultureInfo.InvariantCulture, $"the title starts at {titleTop}, under the top bar that ends at {barBottom}"));
    });

    // Every way in but Ctrl+, (the palette, the rail) goes through the page change (#6705).
    [Theory]
    [InlineData("first-run")]
    [InlineData("all-done")]
    public Task Settings_opened_by_a_page_change_starts_at_its_top(string setup) => OnUi(async () =>
    {
        var (window, shell, page) = await OnHomeWithSetup(setup);
        ((SettingsView)window.SettingsSlot.Content!).Margin = new Thickness(0, 0, 0, 900);   // one section may fit the window: this makes the page scroll

        shell.GoTo(PageId.Settings);
        await Until(window, () => FilterBoxHasFocus(window), "opening Settings never put focus in the filter box");
        Settle(window);

        Assert.True(page.Extent.Height > page.Viewport.Height, "the page fits the window, so it could not scroll and this test proves nothing");
        Assert.Equal(0, page.Offset.Y);
    });

    [Fact]
    public Task Continue_on_Home_still_opens_Settings_with_its_step_in_view() => OnUi(async () =>
    {
        var (window, shell, page) = await OnHomeWithSetup("first-run");
        ((SettingsView)window.SettingsSlot.Content!).Margin = new Thickness(0, 900, 0, 0);   // pushes the checklist below the window, so only a scroll shows the step

        shell.Setup.Continue();
        await Until(window, () => FilterBoxHasFocus(window), "opening Settings never put focus in the filter box");
        Settle(window);

        var step = window.GetVisualDescendants().OfType<SetupStepRow>().First(static r => r.DataContext is SetupStepViewModel { IsOpen: true });
        var top = step.TranslatePoint(default, page)!.Value.Y;
        Assert.True(page.Offset.Y > 0 && top >= -0.5 && top < page.Viewport.Height, string.Create(CultureInfo.InvariantCulture, $"the step starts at {top} in a page {page.Viewport.Height} high, scrolled by {page.Offset.Y}"));
    });

    // The page is in the window's tree only after its first layout, so the box may not be there yet.
    private static bool FilterBoxHasFocus(ShellWindow window) =>
        window.GetVisualDescendants().OfType<TextBox>().Any(static t => t.IsFocused && string.Equals(t.Name, "SettingsFilterBox", StringComparison.Ordinal));

    // Setup is finished, so the checklist sits below "This app": G U names it and still goes there.
    [Fact]
    public Task G_U_still_opens_Settings_at_the_checklist() => OnUi(async () =>
    {
        var (window, shell, page) = await OnHomeWithSetup("all-done");

        _ = shell.PressKey("G");
        _ = shell.PressKey("U");
        await Until(window, () => FilterBoxHasFocus(window), "opening Settings never put focus in the filter box");
        Settle(window);

        var top = Named<Control>(window, "SetupChecklist").TranslatePoint(default, page)!.Value.Y;
        Assert.True(top >= -0.5 && top < page.Viewport.Height, string.Create(CultureInfo.InvariantCulture, $"the checklist starts at {top} in a page {page.Viewport.Height} high, scrolled by {page.Offset.Y}"));
    });

    private async Task<(ShellWindow Window, ShellViewModel Shell, ScrollViewer Page)> OnHomeWithSetup(string scenario)
    {
        Server.SetupAnswer = SetupFixture.Answer(scenario);
        var (window, shell) = await Connected(static s => s.Setup.Steps.Count > 0);
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }, shell.Setup);
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        Settle(window);
        return (window, shell, window.SettingsSlot.FindAncestorOfType<ScrollViewer>()!);
    }

    [Fact]
    public Task Command_comma_with_Settings_already_open_puts_focus_back_in_the_filter_box() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        _ = PutSettings(window, shell);
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPress(Key.OemComma, command, PhysicalKey.Comma, keySymbol: ",");
        await Until(window, () => Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Ctrl+, never put focus in the Settings filter box");
        _ = Named<TextBlock>(window, "TitleText").Focus();
        Settle(window);
        Assert.False(Named<TextBox>(window, "SettingsFilterBox").IsFocused);

        window.KeyPress(Key.OemComma, command, PhysicalKey.Comma, keySymbol: ",");

        await Until(window, () => Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Ctrl+, with Settings open did not refocus the filter box");
    });

    [Fact]
    public Task A_filter_that_matches_nothing_hides_the_sections_and_clearing_it_brings_them_back() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var (_, settings) = PutSettings(window, shell);

        settings.Filter = "zzzz";
        Settle(window);
        Assert.False(Visible(window, "ThisAppCard"));
        Assert.False(Visible(window, "ThisAppName"));
        Assert.True(Visible(window, "SettingsNoMatch"));

        settings.Filter = string.Empty;
        Settle(window);
        Assert.True(Visible(window, "ThisAppCard"));
        Assert.True(Visible(window, "ThisAppName"));
        Assert.False(Visible(window, "SettingsNoMatch"));
    });

    [Fact]
    public Task Every_label_shown_in_This_app_matches_its_own_section() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var (_, settings) = PutSettings(window, shell);
        Settle(window);
        // Only labels on screen: a mark hidden by its own binding (the "Changed" mark while nothing changed) is not a word the filter matches.
        var labels = Named<Border>(window, "ThisAppCard").GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text).Where(static s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(labels);

        foreach (var label in labels)
        {
            settings.Filter = label!;
            Assert.True(settings.ShowsThisApp, "typing '" + label + "' hides the section that shows it");
        }
    });

    [Fact]
    public Task The_checklist_follows_the_filter() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }, shell.Setup);
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        shell.GoTo(PageId.Settings);
        settings.Open(SettingsSection.Setup);
        Settle(window);
        Assert.True(Named<Control>(window, "SetupChecklist").IsVisible);

        settings.Filter = "sandbox";
        Settle(window);
        Assert.False(Named<Control>(window, "SetupChecklist").IsVisible);

        settings.Filter = "checklist";
        Settle(window);
        Assert.True(Named<Control>(window, "SetupChecklist").IsVisible);

        settings.Filter = string.Empty;
        Settle(window);
        Assert.True(Named<Control>(window, "SetupChecklist").IsVisible);
    });

    [Fact]
    public Task The_no_match_state_names_the_filter_and_how_to_clear_it() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var (_, settings) = PutSettings(window, shell);

        settings.Filter = "zzzz";
        Settle(window);

        Assert.Equal(Labels.SettingsNoMatch("zzzz"), Named<Border>(window, "SettingsNoMatchName").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Contains(Labels.SettingsNoMatchHint, Named<Control>(window, "SettingsNoMatch").GetVisualDescendants().OfType<TextBlock>().Select(static t => t.Text), StringComparer.Ordinal);
    });

    private async Task<(ShellWindow Window, ShellViewModel Shell, SettingsViewModel Settings, SettingsView View)> FullPage()
    {
        var (window, shell) = await Connected();
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }, shell.Setup, shell.Health.ModelChoice,
            new SandboxSettingsViewModel(shell.Health.Sandbox))
        {
            Library = shell.LibraryRoots,
            LinearConnection = shell.LinearConnection,
            TodoNoteCard = shell.TodoNoteCard,
        };
        var view = new SettingsView { DataContext = settings };
        window.SettingsSlot.Content = view;
        shell.GoTo(PageId.Settings);
        Settle(window);
        return (window, shell, settings, view);
    }

    [Fact]
    public Task Reading_the_text_of_a_full_Settings_page_takes_a_few_milliseconds() => OnUi(async () =>
    {
        var (_, _, settings, view) = await FullPage();
        view.CollectShownText(settings);   // warm: the first walk builds the lazy parts

        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            view.CollectShownText(settings);
        }

        watch.Stop();
        var each = watch.Elapsed.TotalMilliseconds / 10;
        var line = "CollectShownText on a full Settings page: " + each.ToString("F2", CultureInfo.InvariantCulture) + " ms per walk";
        TestContext.Current.SendDiagnosticMessage(line);
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        Assert.True(each < 50, "one walk took " + each.ToString("F1", CultureInfo.InvariantCulture) + " ms");
    });

    [Fact]
    public Task A_word_inside_a_collapsed_setup_step_still_keeps_the_checklist() => OnUi(async () =>
    {
        var (window, shell, settings, view) = await FullPage();
        await Until(window, () => shell.Setup.Steps.Count > 0, "the setup steps never loaded");
        foreach (var expander in Named<Control>(window, "SetupChecklist").GetVisualDescendants().OfType<Expander>())
        {
            expander.IsExpanded = false;
        }

        Settle(window);
        view.CollectShownText(settings);
        settings.Filter = "browse";

        Assert.True(settings.ShowsSetup, "'browse' is in step 1's folder row, which is collapsed: the walk missed it");
    });

    [Fact]
    public Task A_row_changed_while_the_box_has_text_is_seen_by_the_next_letter() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        var url = new Uri("http://127.0.0.1:7410/");
        var card = new LibraryRootsViewModel(() => url, Server, Folders, Clock);
        await card.Refresh(url, Token);
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }) { Library = card };
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        shell.GoTo(PageId.Settings);
        Settle(window);
        settings.Filter = "p";   // the box has text before the row changes

        Server.LibraryAnswer = new RouteAnswer(HttpStatusCode.OK, GoldenFiles.Api("library", "ok").Replace("\"unreadable\": null", "\"unreadable\": \"permission denied\"", StringComparison.Ordinal));
        await card.Refresh(url, Token);
        Settle(window);
        settings.Filter = "pe";   // one more letter: the words are read again

        settings.Filter = "permission";
        Assert.True(settings.ShowsLibrary, "the filter used the words read before the row became unreadable");
    });

    private static readonly string[] _orderedNames = ["ThisAppName", "ThisAppCard", "SetupChecklist"];

    private async Task<(ShellWindow Window, ShellViewModel Shell, SettingsViewModel Settings, SettingsView View, Preferences Prefs)> WithSetup(string scenario)
    {
        Server.SetupAnswer = SetupFixture.Answer(scenario);
        var (window, shell) = await Connected(static s => s.Setup.Steps.Count > 0);
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var settings = new SettingsViewModel(prefs, new FakeMotionPreference(), static _ => { }, shell.Setup);
        var view = new SettingsView { DataContext = settings };
        window.SettingsSlot.Content = view;
        shell.GoTo(PageId.Settings);
        Settle(window);
        return (window, shell, settings, view, prefs);
    }

    private static string[] Order(SettingsView view) =>
        [.. view.FindControl<StackPanel>("SettingsBody")!.Children.Select(static c => c.Name ?? string.Empty).Where(static n => _orderedNames.Contains(n, StringComparer.Ordinal))];

    [Fact]
    public Task This_app_is_above_the_checklist_when_setup_is_done_and_below_it_on_a_first_run() => OnUi(async () =>
    {
        var done = await WithSetup("all-done");
        Assert.Equal(_orderedNames, Order(done.View));

        var first = await WithSetup("first-run");
        Assert.Equal(["SetupChecklist", "ThisAppName", "ThisAppCard"], Order(first.View));
    });

    [Fact]
    public Task This_app_moves_above_the_checklist_when_setup_finishes_while_the_page_is_open() => OnUi(async () =>
    {
        var (window, shell, _, view, _) = await WithSetup("first-run");
        Assert.Equal("SetupChecklist", Order(view)[0]);

        Server.SetupAnswer = SetupFixture.Answer("all-done");
        await shell.Setup.Refresh(SetupFixture.Url, Token);
        Settle(window);

        Assert.Equal(_orderedNames, Order(view));
    });

    [Fact]
    public Task Reset_puts_Text_size_back_hides_itself_hands_focus_to_the_slider_and_is_stored() => OnUi(async () =>
    {
        var (window, _, settings, _, prefs) = await WithSetup("all-done");
        settings.TextScale = 1.2;
        Settle(window);
        Assert.True(Visible(window, "TextSizeReset"));
        AssertCentred(window, "TextSizeText", "TextSizeChanged", "TextSizeReset");

        Named<Button>(window, "TextSizeReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        await prefs.Flush();

        Assert.Equal(1.0, settings.TextScale);
        Assert.False(Visible(window, "TextSizeReset"));
        var slider = Named<Slider>(window, "TextScaleSlider");
        Assert.True(slider.IsFocused, "focus did not go to the Text size slider");
        Assert.Contains(":focus-visible", slider.Classes, StringComparer.Ordinal);
        Assert.Equal(1.0, (await prefs.Load(Token)).TextScale);
    });

    [Fact]
    public Task Reset_turns_Reduce_motion_off_hides_itself_hands_focus_to_the_switch_and_is_stored() => OnUi(async () =>
    {
        var (window, _, settings, _, prefs) = await WithSetup("all-done");
        settings.ReduceMotion = true;
        Settle(window);
        Assert.True(Visible(window, "ReduceMotionReset"));
        AssertCentred(window, "ReduceMotionText", "ReduceMotionChanged", "ReduceMotionReset");

        Named<Button>(window, "ReduceMotionReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        await prefs.Flush();

        Assert.False(settings.ReduceMotion);
        Assert.False(Visible(window, "ReduceMotionReset"));
        var toggle = Named<ToggleSwitch>(window, "ReduceMotionSwitch");
        Assert.True(toggle.IsFocused, "focus did not go to the Reduce motion switch");
        Assert.Contains(":focus-visible", toggle.Classes, StringComparer.Ordinal);
        Assert.False((await prefs.Load(Token)).ReduceMotion);
    });

    [Fact]
    public Task The_filter_placeholder_is_drawn_in_Ink() => OnUi(async () =>
    {
        var (window, _, _, _, _) = await WithSetup("all-done");
        var box = Named<TextBox>(window, "SettingsFilterBox");

        var expected = Assert.IsType<ISolidColorBrush>(box.FindResource("Brush.Ink"), exactMatch: false);

        Assert.Equal(expected.Color, Assert.IsType<ISolidColorBrush>(box.PlaceholderForeground, exactMatch: false).Color);
    });

    // The name, the Changed chip and Reset share one centre line (within a pixel) while a setting is changed.
    private static void AssertCentred(Window window, params string[] names)
    {
        var centres = names.Select(n => { var c = Named<Control>(window, n); return c.TranslatePoint(new Point(0, c.Bounds.Height / 2), window)!.Value.Y; }).ToList();
        Assert.True(centres.Max() - centres.Min() <= 1.0, "centres differ: " + string.Join(", ", centres.Select(static y => y.ToString("F1", CultureInfo.InvariantCulture))));
    }
}
