using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>A file the guide names.</summary>
/// <param name="Path">The file.</param>
/// <param name="Open">Shows it in the diff.</param>
internal sealed record PhoneGuideFile(string Path, PhoneCommand Open)
{
    public string Spoken => $"Show {Path} in the diff";
}
