using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Views;

/// <summary>
/// Where Settings' appearance meets the theme: the apply callback a <see cref="SettingsViewModel"/> is built with. It
/// scales the type ramp (<see cref="TextScale"/>) and sets the motion durations (<see cref="Motion"/>) in the app's
/// resources; <see cref="Follow"/> keeps the root's reduced-motion class for the stock controls.
/// </summary>
internal static class SettingsTheme
{
    /// <summary>The callback that applies an appearance to <paramref name="resources"/> (the app's resources).</summary>
    /// <param name="resources">The app's resources, with the tokens merged in.</param>
    /// <returns>The callback.</returns>
    internal static Action<AppearanceSettings> For(IResourceDictionary resources) => appearance =>
    {
        TextScale.Apply(resources, appearance.TextScale);
        Motion.Apply(resources, appearance.ReduceMotion);
    };

    /// <summary>The callback that applies an appearance to <paramref name="app"/> (its resources and its requested theme variant).</summary>
    /// <param name="app">The running app.</param>
    /// <returns>The callback.</returns>
    internal static Action<AppearanceSettings> For(Application app)
    {
        var apply = For(app.Resources);
        return appearance =>
        {
            apply(appearance);
            app.RequestedThemeVariant = Variant(appearance.Theme);
        };
    }

    /// <summary>The Avalonia theme variant for a stored theme choice: dark, light, or the computer's choice.</summary>
    /// <param name="theme">The stored value.</param>
    /// <returns>The matching <see cref="ThemeVariant"/>.</returns>
    internal static ThemeVariant Variant(string theme) =>
        string.Equals(theme, UiPreferences.ThemeLight, StringComparison.Ordinal) ? ThemeVariant.Light
        : string.Equals(theme, UiPreferences.ThemeSystem, StringComparison.Ordinal) ? ThemeVariant.Default
        : ThemeVariant.Dark;

    /// <summary>The class, on the desktop's window or a phone's one view, under which Theme/FluentOverrides.axaml turns stock controls' own transitions off.</summary>
    internal const string ReducedMotionClass = "reduce-motion";

    /// <summary>
    /// Keeps <paramref name="root"/>'s <see cref="ReducedMotionClass"/> in step with <paramref name="settings"/>: stock
    /// Fluent controls animate on fixed durations the Motion.* tokens don't reach (§11.4).
    /// </summary>
    /// <param name="root">The desktop's window, or the one view of a phone.</param>
    /// <param name="settings">Settings, whose reduced motion the class follows (it raises its changes on the UI thread).</param>
    internal static void Follow(StyledElement root, SettingsViewModel settings)
    {
        root.Classes.Set(ReducedMotionClass, settings.IsMotionReduced);
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.IsMotionReduced))
            {
                root.Classes.Set(ReducedMotionClass, settings.IsMotionReduced);
            }
        };
    }
}
