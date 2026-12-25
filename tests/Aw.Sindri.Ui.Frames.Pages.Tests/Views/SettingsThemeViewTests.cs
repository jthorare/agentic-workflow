using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>#6112: Settings' Theme picker switches between Dark, Light and System, updates the app's theme variant, persists and resets.</summary>
[Lane(TestLane.Integration)]
public sealed class SettingsThemeViewTests
{
    private readonly InMemoryPreferencesStore _store = new();
    private readonly Preferences _preferences;
    private readonly FakeMotionPreference _os = new();
    private readonly List<Window> _windows = [];

    public SettingsThemeViewTests()
    {
        _preferences = new Preferences(_store);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsThemeViewTests).Assembly)
            .Dispatch(async () =>
            {
                try
                {
                    await body();
                }
                finally
                {
                    SettingsTheme.For(Application.Current!)(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeDark)); // why: the headless session starts the app
                    _windows.ForEach(static w => w.Close());
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            }, Token);

    private async Task<(Window Window, SettingsViewModel Settings)> Show()
    {
        var settings = new SettingsViewModel(_preferences, _os, SettingsTheme.For(Application.Current!)); // why: the headless session starts the app
        await settings.Load(Token);
        var window = new Window { Width = 900, Height = 600, Content = new SettingsView { DataContext = settings } };
        _windows.Add(window);
        SettingsTheme.Follow(window, settings);
        window.Show();
        Settle(window);
        return (window, settings);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Window window, string name)
        where T : Control => window.GetLogicalDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    [Fact]
    public Task Picking_Light_and_System_switches_the_app_theme_and_saves() => OnUi(async () =>
    {
        var (window, settings) = await Show();
        using (settings)
        {
            var dark = Find<Button>(window, "ThemeDarkButton");
            var light = Find<Button>(window, "ThemeLightButton");
            var system = Find<Button>(window, "ThemeSystemButton");
            var reset = Find<Button>(window, "ThemeReset");

            Assert.Contains("selected", dark.Classes, StringComparer.Ordinal);
            Assert.False(reset.IsEffectivelyVisible);
            Assert.Equal(Labels.ThemeDark, AutomationProperties.GetName(dark));
            Assert.Equal(Labels.ThemeLight, AutomationProperties.GetName(light));
            Assert.Equal(Labels.ThemeSystem, AutomationProperties.GetName(system));

            light.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            await _preferences.Flush();

            Assert.Equal(UiPreferences.ThemeLight, settings.Theme);
            Assert.Contains("selected", light.Classes, StringComparer.Ordinal);
            Assert.True(reset.IsEffectivelyVisible);
            Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant); // why: the headless session starts the app
            Assert.Equal(UiPreferences.ThemeLight, (await new Preferences(_store).Load(Token)).Theme);

            system.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            await _preferences.Flush();

            Assert.Equal(UiPreferences.ThemeSystem, settings.Theme);
            Assert.Contains("selected", system.Classes, StringComparer.Ordinal);
            Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant); // why: as above
        }
    });

    [Fact]
    public Task Reset_puts_Theme_back_to_dark_hides_itself_and_focuses_Dark() => OnUi(async () =>
    {
        var (window, settings) = await Show();
        using (settings)
        {
            var dark = Find<Button>(window, "ThemeDarkButton");
            var light = Find<Button>(window, "ThemeLightButton");
            var reset = Find<Button>(window, "ThemeReset");

            light.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            Assert.True(reset.IsEffectivelyVisible);

            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            await _preferences.Flush();

            Assert.Equal(UiPreferences.ThemeDark, settings.Theme);
            Assert.False(reset.IsEffectivelyVisible);
            Assert.True(dark.IsFocused);
            Assert.Contains(":focus-visible", dark.Classes, StringComparer.Ordinal);
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant); // why: the headless session starts the app
        }
    });
}
