namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>One row of Settings' list of sections.</summary>
/// <param name="Section">The section.</param>
/// <param name="Name">What the row says.</param>
internal sealed record SettingsSectionEntry(SettingsSection Section, string Name);
