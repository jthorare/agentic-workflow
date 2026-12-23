namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A button that opens a web page.</summary>
/// <param name="Label">Its words.</param>
/// <param name="Address">The page, always https.</param>
internal sealed record CardLink(string Label, Uri Address);
