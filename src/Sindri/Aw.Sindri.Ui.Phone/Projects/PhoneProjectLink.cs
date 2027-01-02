namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>One link of a project.</summary>
/// <param name="Label">Its words.</param>
/// <param name="Address">Where it goes.</param>
internal sealed record PhoneProjectLink(string Label, Uri Address);
