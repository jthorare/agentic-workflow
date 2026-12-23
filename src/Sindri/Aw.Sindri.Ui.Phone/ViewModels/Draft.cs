using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What is typed for a workflow's question.</summary>
internal sealed class Draft : ObservableObject
{
    /// <summary>Gets or sets the typed text.</summary>
    public string Text
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSend));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether the question changed since it was typed.</summary>
    public bool Changed { get; private set; }

    /// <summary>Gets a value indicating whether it can be sent.</summary>
    public bool CanSend => !string.IsNullOrWhiteSpace(Text);
}
