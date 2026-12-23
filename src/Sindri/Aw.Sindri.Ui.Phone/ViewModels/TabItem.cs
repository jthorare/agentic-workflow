namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tab of the bar.</summary>
/// <param name="Label">Its word.</param>
/// <param name="IsOn">True for the one that shows.</param>
/// <param name="Open">What a tap does.</param>
/// <param name="Badge">How many things wait there, or null.</param>
/// <param name="Icon">Its drawing, as path data.</param>
internal sealed record TabItem(string Label, bool IsOn, PhoneCommand Open, string? Badge = null, string Icon = Views.PhoneIcons.Other);
