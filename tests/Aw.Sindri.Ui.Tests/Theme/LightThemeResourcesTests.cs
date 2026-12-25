using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>#6112: SindriApp resolves the light tokens under ThemeVariant.Light without changing ThemeVariant.Dark, and SettingsTheme switches the app's RequestedThemeVariant.</summary>
[Lane(TestLane.Integration)]
public sealed class LightThemeResourcesTests
{
    private static readonly TokenFile _dark = TokenFile.Load();
    private static readonly Lazy<TokenFile> _light = new(static () => TokenFile.Load("Tokens.Light.axaml"));
    private static readonly string[] _brushes = ["Canvas", "Surface1", "Surface2", "Ink", "InkSubtle", "Primary", "PrimaryHover", "Attention", "Error", "Violet", "VioletSoft"];

    private static async Task OnUi(Action body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LightThemeResourcesTests).Assembly)
            .Dispatch(() =>
            {
                body();
                return true;
            }, TestContext.Current.CancellationToken);

    private static object? Resource(string key, ThemeVariant variant) =>
        Application.Current!.TryGetResource(key, variant, out var value) ? value : null; // why: the headless session starts the app

    private static string Hex(Color c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:x2}{c.G:x2}{c.B:x2}");

    [Fact]
    public Task Light_theme_resolves_light_brushes_while_dark_theme_is_unchanged() => OnUi(() =>
    {
        foreach (var name in _brushes)
        {
            var lightBrush = Assert.IsType<SolidColorBrush>(Resource("Brush." + name, ThemeVariant.Light), exactMatch: false);
            var darkBrush = Assert.IsType<SolidColorBrush>(Resource("Brush." + name, ThemeVariant.Dark), exactMatch: false);
            Assert.Equal(_light.Value.Color(name), Hex(lightBrush.Color));
            Assert.Equal(_dark.Color(name), Hex(darkBrush.Color));
        }

        Assert.Equal(_light.Value.Color("Surface1"), Hex(Assert.IsType<SolidColorBrush>(Resource("ButtonBackground", ThemeVariant.Light), exactMatch: false).Color));
        Assert.Equal(_dark.Color("Surface1"), Hex(Assert.IsType<SolidColorBrush>(Resource("ButtonBackground", ThemeVariant.Dark), exactMatch: false).Color));
        Assert.Equal(_light.Value.Color("PrimaryHoverFill"), Hex(Assert.IsType<SolidColorBrush>(Resource("AccentButtonBackgroundPointerOver", ThemeVariant.Light), exactMatch: false).Color));
        Assert.Equal(_dark.Color("PrimaryHoverFill"), Hex(Assert.IsType<SolidColorBrush>(Resource("AccentButtonBackgroundPointerOver", ThemeVariant.Dark), exactMatch: false).Color));
    });

    [Fact]
    public void SettingsTheme_maps_dark_light_and_system_to_their_variants()
    {
        Assert.Equal(ThemeVariant.Dark, SettingsTheme.Variant(UiPreferences.ThemeDark));
        Assert.Equal(ThemeVariant.Light, SettingsTheme.Variant(UiPreferences.ThemeLight));
        Assert.Equal(ThemeVariant.Default, SettingsTheme.Variant(UiPreferences.ThemeSystem));
        Assert.Equal(ThemeVariant.Dark, SettingsTheme.Variant("unknown"));
    }

    [Fact]
    public Task SettingsTheme_applies_the_selected_theme_variant_to_the_app() => OnUi(() =>
    {
        var app = Application.Current!; // why: the headless session starts the app
        var apply = SettingsTheme.For(app);
        try
        {
            apply(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeLight));
            Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);

            apply(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeSystem));
            Assert.Equal(ThemeVariant.Default, app.RequestedThemeVariant);

            apply(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeDark));
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        }
        finally
        {
            apply(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeDark));
        }
    });
}
