using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The second, deliberate tap before this phone pairs with another Sindri install behind a computer it knows.</summary>
internal sealed class NewInstallViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="name">The computer's name.</param>
    /// <param name="detail">The link's line with both install ids.</param>
    /// <param name="use">What 'Use this install' does.</param>
    /// <param name="cancel">What Cancel does.</param>
    internal NewInstallViewModel(string name, string detail, Func<Task> use, Action cancel)
    {
        (Name, Detail, Use, Cancel) = (name, detail, new PhoneCommand(use), new PhoneCommand(cancel));
    }

    /// <summary>Gets the computer's name.</summary>
    public string Name { get; }

    /// <summary>Gets the line with both install ids.</summary>
    public string Detail { get; }

    /// <summary>Gets what 'Use this install' does.</summary>
    public PhoneCommand Use { get; }

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }
}
