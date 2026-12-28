namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One computer on the Notifications page.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Line">Where it stands.</param>
/// <param name="IsOn">Its switch.</param>
/// <param name="Toggle">What the switch does.</param>
internal sealed record NoticeRow(string Name, string Line, bool IsOn, PhoneCommand Toggle);
