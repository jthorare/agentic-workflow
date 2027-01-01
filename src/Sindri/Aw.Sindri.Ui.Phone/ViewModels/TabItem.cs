using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tab of the bar. It is made once, and so its button and its drawing are too; only what it says changes.</summary>
/// <param name="label">Its word.</param>
/// <param name="icon">Its drawing, as path data.</param>
/// <param name="open">What a tap does.</param>
internal sealed class TabItem(string label, string icon, PhoneCommand open) : ObservableObject
{
    /// <summary>Gets its word.</summary>
    public string Label { get; } = label;

    /// <summary>Gets its drawing, as path data.</summary>
    public string Icon { get; } = icon;

    /// <summary>Gets what a tap does.</summary>
    public PhoneCommand Open { get; } = open;

    /// <summary>Gets a value indicating whether it is the one that shows.</summary>
    public bool IsOn { get; private set => Set(ref field, value); }

    /// <summary>Gets how many things wait there, or null.</summary>
    public string? Badge { get; private set => Set(ref field, value); }

    internal void Show(PhonePage page) => (IsOn, Badge) = (page.IsShown, page.Model.Badge);
}
