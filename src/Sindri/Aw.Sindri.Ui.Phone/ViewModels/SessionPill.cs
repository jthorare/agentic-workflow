namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One session on the Live Wall.</summary>
/// <param name="Name">What it is called; text from the computer, shown as it is.</param>
/// <param name="IsOn">Whether its terminal shows.</param>
/// <param name="Open">Shows its terminal.</param>
internal sealed record SessionPill(string Name, bool IsOn, PhoneCommand Open);
