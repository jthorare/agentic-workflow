using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One time the lock may wait. It stays the same object while the mark moves, so its row on the screen stays too.</summary>
internal sealed class LockChoice : ObservableObject
{
    /// <summary>The choice.</summary>
    /// <param name="label">Its words.</param>
    /// <param name="isOn">True for the chosen one.</param>
    /// <param name="choose">What a tap does.</param>
    internal LockChoice(string label, bool isOn, PhoneCommand choose)
    {
        (Label, IsOn, Choose) = (label, isOn, choose);
    }

    /// <summary>Gets its words.</summary>
    public string Label { get; }

    /// <summary>Gets a value indicating whether it is the chosen one.</summary>
    public bool IsOn
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>Gets what a tap does.</summary>
    public PhoneCommand Choose { get; }
}
