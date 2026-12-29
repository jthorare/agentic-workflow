using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>One repo or one agent in an open list. It stays while the list names it.</summary>
/// <param name="key">What it picks: a repo's name, an agent's id.</param>
/// <param name="open">Picks it.</param>
internal sealed class StartChoice(string key, PhoneCommand open) : ObservableObject
{
    /// <summary>Gets what it picks.</summary>
    internal string Key => key;

    /// <summary>Gets what picks it.</summary>
    public PhoneCommand Open => open;

    /// <summary>Gets its name.</summary>
    public string Label
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    } = string.Empty;

    /// <summary>Gets why it can't be started, or null.</summary>
    public string? Reason
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    /// <summary>Gets a value indicating whether it is the picked one.</summary>
    public bool IsOn
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    /// <summary>Gets what a screen reader says.</summary>
    // why: the picked one is told by a check mark, which is a drawing
    public string Spoken => (Reason is null ? Label : Label + ", " + Reason) + (IsOn ? ", selected" : string.Empty);

    /// <summary>Shows what is known of it now.</summary>
    /// <param name="label">Its name.</param>
    /// <param name="reason">Why it can't be started, or null.</param>
    /// <param name="isOn">True for the picked one.</param>
    internal void Show(string label, string? reason, bool isOn) => (Label, Reason, IsOn) = (label, reason, isOn);
}
