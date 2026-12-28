using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>Settings' colour theme picker (<see cref="SettingsViewModel"/>, continued; #6112): dark, light or the computer's choice.</summary>
internal sealed partial class SettingsViewModel
{
    /// <summary>The theme row's label.</summary>
    public string ThemeLabel { get; } = Labels.Theme;

    /// <summary>The Dark button's label.</summary>
    public string DarkThemeLabel { get; } = Labels.ThemeDark;

    /// <summary>The Light button's label.</summary>
    public string LightThemeLabel { get; } = Labels.ThemeLight;

    /// <summary>The System button's label.</summary>
    public string SystemThemeLabel { get; } = Labels.ThemeSystem;

    /// <summary>The chosen colour theme (<see cref="UiPreferences.ThemeDark"/>, <see cref="UiPreferences.ThemeLight"/> or <see cref="UiPreferences.ThemeSystem"/>).</summary>
    public string Theme
    {
        get;
        set
        {
            var clamped = UiPreferences.ClampTheme(value);
            if (string.Equals(field, clamped, StringComparison.Ordinal))
            {
                return;
            }

            field = clamped;
            OnChanged(nameof(Theme));
            OnChanged(nameof(IsDarkTheme));
            OnChanged(nameof(IsLightTheme));
            OnChanged(nameof(IsSystemTheme));
            Changed();
        }
    } = UiPreferences.Defaults.Theme;

    /// <summary>True when the dark look is selected.</summary>
    public bool IsDarkTheme => string.Equals(Theme, UiPreferences.ThemeDark, StringComparison.Ordinal);

    /// <summary>True when the light look is selected.</summary>
    public bool IsLightTheme => string.Equals(Theme, UiPreferences.ThemeLight, StringComparison.Ordinal);

    /// <summary>True when the app follows the computer's choice.</summary>
    public bool IsSystemTheme => string.Equals(Theme, UiPreferences.ThemeSystem, StringComparison.Ordinal);

    /// <summary>True when the theme differs from its default (<see cref="UiPreferences.ThemeDark"/>).</summary>
    public bool ThemeChanged => !string.Equals(Theme, UiPreferences.Defaults.Theme, StringComparison.Ordinal);

    /// <summary>The Theme Reset button's name.</summary>
    public string ResetThemeName => Labels.SettingResetName(ThemeLabel);

    /// <summary>The theme picker's accessible name: "Theme, changed" while it is not the default.</summary>
    public string ThemeName => ThemeChanged ? Labels.SettingChangedName(ThemeLabel) : ThemeLabel;

    /// <summary>Selects the dark look.</summary>
    internal void SelectDarkTheme() => Theme = UiPreferences.ThemeDark;

    /// <summary>Selects the light look.</summary>
    internal void SelectLightTheme() => Theme = UiPreferences.ThemeLight;

    /// <summary>Follows the computer's look.</summary>
    internal void SelectSystemTheme() => Theme = UiPreferences.ThemeSystem;

    /// <summary>Puts the theme back to dark.</summary>
    internal void ResetTheme() => Theme = UiPreferences.Defaults.Theme;
}
