using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>What Settings asks the theme to show: the type ramp's scale, whether motion is reduced (effective: the OS setting or the in-app switch) and the chosen colour theme.</summary>
/// <param name="TextScale">The type ramp's scale (0.9–1.3).</param>
/// <param name="ReduceMotion">True when every motion duration is 0.</param>
/// <param name="Theme">The colour theme: <see cref="UiPreferences.ThemeDark"/>, <see cref="UiPreferences.ThemeLight"/> or <see cref="UiPreferences.ThemeSystem"/>.</param>
internal sealed record AppearanceSettings(double TextScale, bool ReduceMotion, string Theme = UiPreferences.ThemeDark);
