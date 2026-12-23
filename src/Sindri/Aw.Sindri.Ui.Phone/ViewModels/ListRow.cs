namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One row of the list beside the picked item.</summary>
internal sealed record ListRow(string Title, string Summary, bool IsOn, PhoneCommand Open);
