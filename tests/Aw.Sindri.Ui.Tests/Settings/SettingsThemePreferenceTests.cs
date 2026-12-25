using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>#6112: Settings offers dark, light and the computer's choice; the pick is clamped, stored, filterable and resettable.</summary>
[Lane(TestLane.Unit)]
public sealed class SettingsThemePreferenceTests
{
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeMotionPreference _os = new();
    private readonly List<AppearanceSettings> _applied = [];
    private readonly Preferences _preferences;

    public SettingsThemePreferenceTests()
    {
        _preferences = new Preferences(_store);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SettingsViewModel Settings() => new(_preferences, _os, _applied.Add);

    private Task<UiPreferences> Stored() => new Preferences(_store).Load(Token).AsTask();

    [Fact]
    public void The_default_theme_is_dark_and_missing_or_unknown_values_clamp_to_dark()
    {
        Assert.Equal(UiPreferences.ThemeDark, UiPreferences.Defaults.Theme);
        Assert.Equal(UiPreferences.ThemeDark, PreferencesJson.Read("""{"version":1}"""u8).Theme);
        Assert.Equal(UiPreferences.ThemeDark, (UiPreferences.Defaults with { Theme = "sepia" }).Clamp().Theme);
    }

    [Theory]
    [InlineData(UiPreferences.ThemeDark)]
    [InlineData(UiPreferences.ThemeLight)]
    [InlineData(UiPreferences.ThemeSystem)]
    public void Each_theme_choice_round_trips_through_preferences_json(string theme)
    {
        var kept = UiPreferences.Defaults with { Theme = theme };

        var read = PreferencesJson.Read(PreferencesJson.Write(kept));

        Assert.Equal(theme, read.Theme);
        Assert.Equal(kept, read);
    }

    [Fact]
    public async Task Load_applies_the_stored_theme()
    {
        await _preferences.Update(static p => p with { Theme = UiPreferences.ThemeLight });
        using var settings = Settings();

        await settings.Load(Token);

        Assert.Equal(UiPreferences.ThemeLight, settings.Theme);
        Assert.True(settings.IsLightTheme);
        Assert.False(settings.IsDarkTheme);
        Assert.False(settings.IsSystemTheme);
        Assert.Equal(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeLight), Assert.Single(_applied));
    }

    [Fact]
    public async Task Changing_the_theme_applies_saves_and_marks_it_changed_until_reset()
    {
        await _preferences.Update(static p => p with { SheetWidth = 600 });
        using var settings = Settings();
        await settings.Load(Token);

        settings.SelectSystemTheme();
        await _preferences.Flush();

        Assert.True(settings.IsSystemTheme);
        Assert.True(settings.ThemeChanged);
        Assert.Equal(1, settings.ChangedCount);
        Assert.Equal(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeSystem), _applied[^1]);
        Assert.Equal(UiPreferences.Defaults with { SheetWidth = 600, Theme = UiPreferences.ThemeSystem }, await Stored());

        settings.ResetTheme();
        await _preferences.Flush();

        Assert.True(settings.IsDarkTheme);
        Assert.False(settings.ThemeChanged);
        Assert.Equal(0, settings.ChangedCount);
        Assert.Equal(new AppearanceSettings(1.0, ReduceMotion: false, UiPreferences.ThemeDark), _applied[^1]);
        Assert.Equal(UiPreferences.ThemeDark, (await Stored()).Theme);
    }

    [Theory]
    [InlineData("theme")]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("system")]
    public void Settings_filter_matches_theme_words_under_This_app(string word)
    {
        Assert.True(SettingsFilter.Matches(SettingsSection.ThisApp, word));
        Assert.False(SettingsFilter.Matches(SettingsSection.Sandbox, word));
    }

    [Fact]
    public void The_command_palette_lists_the_Theme_setting()
    {
        var controls = new CatalogViewModel(new FakeClipboard(), new FakeTimeProvider(A.Noon));
        var palette = new CommandPaletteViewModel(controls, static _ => { }, static _ => { }) { OpenSetting = static _ => { } };

        palette.Open();

        var entry = palette.Entries.Single(static e => string.Equals(e.Id, "setting:Theme", StringComparison.Ordinal));
        Assert.Equal(Labels.Theme, entry.Label);
        Assert.Equal("theme", entry.SettingWords);
    }
}
