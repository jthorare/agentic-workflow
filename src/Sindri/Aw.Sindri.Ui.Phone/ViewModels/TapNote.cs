using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Why the last tap didn't count: Sindri refused it, or the phone didn't send it. It stays until the person taps again or closes it. No read clears it.</summary>
internal sealed class TapNote : ObservableObject
{
    internal TapNote()
    {
        Close = new PhoneCommand(() => Text = null);
    }

    /// <summary>Gets or sets the reason, or null.</summary>
    public string? Text { get; internal set => Set(ref field, value); }

    /// <summary>Gets what takes it off the screen.</summary>
    public PhoneCommand Close { get; }
}
