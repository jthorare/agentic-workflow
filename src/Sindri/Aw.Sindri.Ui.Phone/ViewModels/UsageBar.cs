namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One window of one provider as the tab shows it.</summary>
/// <param name="Label">The window's name.</param>
/// <param name="Used">The share used for the bar, or null when there is no current figure and no bar is drawn.</param>
/// <param name="Text">The line under it.</param>
internal sealed record UsageBar(string Label, double? Used, string Text);
