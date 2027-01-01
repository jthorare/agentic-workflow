using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>One Linear project that can be put on the page.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Detail">Its lead, its state and its open issues.</param>
/// <param name="Attach">Puts it on the page.</param>
internal sealed record PhoneLinearChoice(string Name, string Detail, PhoneCommand Attach)
{
    public string Spoken => $"Add {Name}, {Detail}";
}
