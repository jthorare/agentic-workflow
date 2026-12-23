namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tab of the bar.</summary>
/// <param name="Tab">Which one.</param>
/// <param name="Label">Its word.</param>
/// <param name="IsOn">True for the one that shows.</param>
/// <param name="Open">What a tap does.</param>
/// <param name="Badge">How many things wait there, or null.</param>
internal sealed record TabItem(PhoneTab Tab, string Label, bool IsOn, PhoneCommand Open, string? Badge = null);
