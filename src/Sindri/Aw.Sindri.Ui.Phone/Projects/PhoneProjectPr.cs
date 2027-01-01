using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>One open PR of a project.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Detail">Its repo, its number and whom it waits on.</param>
/// <param name="Open">Goes to it in Reviews.</param>
internal sealed record PhoneProjectPr(string Title, string Detail, PhoneCommand Open)
{
    public string Spoken => $"{Title}, {Detail}, open in Reviews";
}
