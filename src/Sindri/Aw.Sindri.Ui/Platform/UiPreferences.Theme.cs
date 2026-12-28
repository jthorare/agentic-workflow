namespace Aw.Sindri.Ui.Platform;

/// <summary>The colour theme preference (<see cref="UiPreferences"/>, continued; #6112): dark, light or the computer's choice.</summary>
internal sealed partial record UiPreferences
{
    /// <summary>The dark look: the first run's pick.</summary>
    internal const string ThemeDark = "dark";

    /// <summary>The light look.</summary>
    internal const string ThemeLight = "light";

    /// <summary>Follow the computer's dark or light setting.</summary>
    internal const string ThemeSystem = "system";

    /// <summary>Clamps a stored theme string to one of the three known picks, defaulting to <see cref="ThemeDark"/>.</summary>
    /// <param name="theme">The stored value.</param>
    /// <returns>The clamped theme key.</returns>
    internal static string ClampTheme(string? theme) =>
        string.Equals(theme, ThemeLight, StringComparison.Ordinal) ? ThemeLight
        : string.Equals(theme, ThemeSystem, StringComparison.Ordinal) ? ThemeSystem
        : ThemeDark;
}
