using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>The line over a group of projects. Finished and Hidden open and close with a tap on theirs.</summary>
/// <param name="id">Which group.</param>
/// <param name="toggle">What a tap does, or null for a group that always shows.</param>
internal sealed class ProjectHeading(string id, PhoneCommand? toggle = null) : ObservableObject
{
    public string Text { get; private set => Set(ref field, value); } = string.Empty;

    public bool IsOpen { get; private set => Set(ref field, value); } = true;

    public string Spoken { get; private set => Set(ref field, value); } = string.Empty;

    public bool IsFold => Toggle is not null;

    public PhoneCommand? Toggle { get; } = toggle;

    internal string Id { get; } = id;

    internal void Show(string text, bool isOpen)
    {
        (Text, IsOpen) = (text, isOpen);
        Spoken = IsFold ? $"{text}, {(isOpen ? "expanded" : "collapsed")}" : text;
    }
}
