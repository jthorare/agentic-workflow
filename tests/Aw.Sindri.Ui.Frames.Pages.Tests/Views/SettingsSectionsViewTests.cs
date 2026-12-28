using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Sandbox;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>The Settings page's list of sections: no setting is lost, one section shows at a time, and the keyboard does the whole task.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SettingsSectionsViewTests : FrameHost
{
    // Every setting the one long page had, by the name of its control.
    private static readonly string[] _settingNames =
    [
        "SetupChecklist", "ModelChoiceLine", "ModelChoiceCopy", "LabelChoiceLine", "SurfaceChoiceLine", "SandboxSettings", "LibraryRoots",
        "LinearConnectionSettings", "TodoNoteSettings", "RemoteAccessSettings", "BannersSwitch", "ThemeDarkButton", "ThemeLightButton",
        "ThemeSystemButton", "ThemeReset", "ReduceMotionSwitch", "ReduceMotionReset", "TextScaleSlider", "TextSizeReset",
        "HomeAsRowsSwitch", "StartTourButton",
    ];

    [Fact]
    public Task Every_setting_of_the_long_page_is_in_exactly_one_section() => OnUi(async () =>
    {
        var (_, _, view) = await FullPage();
        var controls = view.GetLogicalDescendants().OfType<Control>().ToList();

        Assert.All(_settingNames, name =>
        {
            var control = Assert.Single(controls, c => string.Equals(c.Name, name, StringComparison.Ordinal));
            var chain = control.GetSelfAndLogicalAncestors().ToList();
            var sections = view.Parts().Where(p => p.Parts.Any(part => part is not null && chain.Contains(part))).Select(static p => p.Section).ToList();
            Assert.True(sections.Count == 1, name + " is in " + sections.Count + " sections");
        });
    });

    [Fact]
    public Task Every_block_of_the_page_belongs_to_exactly_one_section() => OnUi(async () =>
    {
        var (_, _, view) = await FullPage();
        var body = view.GetLogicalDescendants().OfType<StackPanel>().Single(static p => string.Equals(p.Name, "SettingsBody", StringComparison.Ordinal));
        var parts = view.Parts().SelectMany(static p => p.Parts).ToList();

        Assert.All(body.Children, child => Assert.Single(parts, part => ReferenceEquals(part, child)));
        Assert.Equal(Enum.GetValues<SettingsSection>(), view.Parts().Select(static p => p.Section));
    });

    [Fact]
    public Task Only_the_chosen_section_shows() => OnUi(async () =>
    {
        var (window, settings, _) = await FullPage();

        settings.Open(SettingsSection.Sandbox);
        Settle(window);

        Assert.True(Named<Control>(window, "SandboxSettingsSlot").IsEffectivelyVisible);
        Assert.False(Named<Control>(window, "ThisAppCard").IsEffectivelyVisible);
        Assert.False(Named<Control>(window, "SetupChecklist").IsEffectivelyVisible);
    });

    [Fact]
    public Task Down_from_the_search_reaches_the_list_arrows_change_the_section_and_Enter_goes_into_it() => OnUi(async () =>
    {
        var (window, settings, _) = await FullPage();
        settings.Open(SettingsSection.Setup);
        Settle(window);
        _ = Named<TextBox>(window, "SettingsFilterBox").Focus(NavigationMethod.Tab);
        var list = Named<ListBox>(window, "SettingsSections");

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.True(list.IsKeyboardFocusWithin, "Down did not reach the list");
        var first = settings.SelectedEntry?.Section;
        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.NotEqual(first, settings.SelectedEntry?.Section);

        Press(window, Key.Enter, PhysicalKey.Enter);

        var body = Named<StackPanel>(window, "SettingsBody");
        await Until(window, () => body.IsKeyboardFocusWithin, "Enter did not go into the section");
    });

    [Fact]
    public Task Enter_in_the_search_opens_the_found_section_with_the_keyboard_in_it() => OnUi(async () =>
    {
        var (window, settings, _) = await FullPage();
        _ = Named<TextBox>(window, "SettingsFilterBox").Focus(NavigationMethod.Tab);
        settings.Filter = "reduce motion";
        Settle(window);

        Press(window, Key.Enter, PhysicalKey.Enter);

        var card = Named<Border>(window, "ThisAppCard");
        await Until(window, () => card.IsKeyboardFocusWithin, "Enter did not open This app");
        Assert.Equal((string.Empty, SettingsSection.ThisApp), (settings.Filter, settings.SelectedEntry?.Section));
    });

    [Fact]
    public Task A_click_on_a_found_section_opens_it_with_the_keyboard_in_it() => OnUi(async () =>
    {
        var (window, settings, _) = await FullPage();
        settings.Filter = "reduce motion";
        Settle(window);
        var row = Named<ListBox>(window, "SettingsSections").ContainerFromIndex(0)!;

        row.RaiseEvent(new TappedEventArgs(InputElement.TappedEvent, null!));
        Settle(window);

        var card = Named<Border>(window, "ThisAppCard");
        await Until(window, () => card.IsKeyboardFocusWithin, "the click left the keyboard nowhere");
    });

    [Fact]
    public Task Esc_clears_the_search_and_then_goes_from_the_section_back_to_the_list() => OnUi(async () =>
    {
        var (window, settings, _) = await FullPage();
        _ = Named<TextBox>(window, "SettingsFilterBox").Focus(NavigationMethod.Tab);
        settings.Filter = "reduce motion";
        Settle(window);
        Press(window, Key.Down, PhysicalKey.ArrowDown);

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.Equal(string.Empty, settings.Filter);
        Assert.True(Named<TextBox>(window, "SettingsFilterBox").IsFocused, "Esc did not go back to the search");

        settings.Open(SettingsSection.ThisApp);
        Settle(window);
        _ = Named<Button>(window, "ThemeDarkButton").Focus(NavigationMethod.Tab);
        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.True(Named<ListBox>(window, "SettingsSections").IsKeyboardFocusWithin, "Esc did not go back to the list");
    });

    [Fact]
    public Task Typed_text_is_still_there_after_looking_at_another_section() => OnUi(async () =>
    {
        Server.LinearConnectionAnswer = RouteAnswer.Api("linear-connection", "not-connected");
        var (window, settings, _) = await FullPage();
        settings.Open(SettingsSection.Connections);
        await Until(window, () => Visible(window, "LinearReadKey"), "the key box never showed");
        var box = Named<TextBox>(window, "LinearReadKey");
        box.Text = "sample-key";

        settings.Open(SettingsSection.ThisApp);
        Settle(window);
        settings.Open(SettingsSection.Connections);
        Settle(window);

        Assert.Same(box, Named<TextBox>(window, "LinearReadKey"));
        Assert.Equal("sample-key", box.Text);
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.3)]
    public Task At_1000_px_every_control_of_every_section_is_inside_the_page(double scale) => OnUi(async () =>
    {
        var theme = SettingsTheme.For(Application.Current!.Resources);   // why: the headless session starts the app
        theme(new AppearanceSettings(scale, ReduceMotion: false));
        try
        {
            var (window, settings, _) = await FullPage(1000);
            AssertEverySectionFits(window, settings, Named<StackPanel>(window, "SettingsBody"));
        }
        finally
        {
            theme(new AppearanceSettings(1.0, ReduceMotion: false));
        }
    });

    // Beside a docked 520 px sheet in a 1100 px window the page has about 532 px.
    [Fact]
    public Task Beside_a_docked_sheet_the_list_gives_way_to_the_section() => OnUi(async () =>
    {
        var (_, settings, view) = await FullPage();
        var window = new Window { Width = 532, Height = 900 };
        var host = (ContentControl)view.Parent!;
        host.Content = null;
        window.Content = view;
        window.Show();
        try
        {
            Settle(window);
            var body = Named<StackPanel>(window, "SettingsBody");
            Assert.True(body.Bounds.Width >= 340, "the section has only " + body.Bounds.Width + " px");
            AssertEverySectionFits(window, settings, body);
        }
        finally
        {
            window.Close();
        }
    });

    private static void AssertEverySectionFits(Window window, SettingsViewModel settings, StackPanel body)
    {
        foreach (var section in settings.SectionList.Select(static e => e.Section).ToList())
        {
            settings.Open(section);
            Settle(window);
            var controls = body.GetVisualDescendants().OfType<Control>().Where(static c => c is Button or TextBox or Slider or ToggleSwitch && c.IsEffectivelyVisible && c.Bounds.Width > 0);
            Assert.All(controls.ToList(), c => Assert.True(c.TranslatePoint(new Point(c.Bounds.Width, 0), body)!.Value.X <= body.Bounds.Width + 0.5, section + ": " + c.Name + " is cut"));
        }
    }

    private static void Press(ShellWindow window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, keySymbol: null);
        Settle(window);
    }

    private async Task<(ShellWindow Window, SettingsViewModel Settings, SettingsView View)> FullPage(double? width = null)
    {
        var (window, shell) = await Connected(width: width);
        var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }, shell.Setup, shell.Health.ModelChoice,
            new SandboxSettingsViewModel(shell.Health.Sandbox), new PickLines(shell.Health.LabelChoice, shell.Health.SurfaceChoice))
        {
            Library = shell.LibraryRoots,
            LinearConnection = shell.LinearConnection,
            TodoNoteCard = shell.TodoNoteCard,
            RemoteAccess = shell.RemoteAccess,
            Banners = shell.Banners,
            StartTour = static () => { },
        };
        var view = new SettingsView { DataContext = settings };
        window.SettingsSlot.Content = view;
        shell.GoTo(PageId.Settings);
        Settle(window);
        return (window, settings, view);
    }
}
