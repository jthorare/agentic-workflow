using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One button of a choice. It stays the same button while another one is picked.</summary>
internal sealed class PickOption(string label, PhoneCommand pick) : ObservableObject
{
    public string Label { get; } = label;

    public PhoneCommand Pick { get; } = pick;

    public bool IsOn
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    public string Spoken => IsOn ? Label + ", selected" : Label;
}
