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

    private static void Press(ShellWindow window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, keySymbol: null);
        Settle(window);
    }

    private async Task<(ShellWindow Window, SettingsViewModel Settings, SettingsView View)> FullPage()
    {
        var (window, shell) = await Connected();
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
