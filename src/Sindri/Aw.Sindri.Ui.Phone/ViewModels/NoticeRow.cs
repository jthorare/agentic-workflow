using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One computer on the Notifications page. It stays the same object while its words and its switch change, so the control on the screen stays too.</summary>
internal sealed class NoticeRow : ObservableObject
{
    /// <summary>The row.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="name">Its name.</param>
    /// <param name="line">Where it stands.</param>
    /// <param name="isOn">Its switch.</param>
    /// <param name="toggle">What the switch does.</param>
    internal NoticeRow(ComputerId id, string name, string line, bool isOn, PhoneCommand toggle)
    {
        (Id, Name, Line, IsOn, Toggle) = (id, name, line, isOn, toggle);
    }

    /// <summary>Gets which computer.</summary>
    internal ComputerId Id { get; }

    /// <summary>Gets its name.</summary>
    public string Name
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets where it stands.</summary>
    public string Line
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether the line says that something went wrong.</summary>
    public bool IsFault
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether its switch is on.</summary>
    public bool IsOn { get; private set; }

    /// <summary>Gets what the switch does.</summary>
    public PhoneCommand Toggle { get; }

    /// <summary>Takes over what a newer reading of the same computer says.</summary>
    /// <param name="now">That reading.</param>
    /// <returns>This row.</returns>
    internal NoticeRow Take(NoticeRow now)
    {
        IsFault = now.IsFault;   // before the line, so that a new fault is said
        (Name, Line, IsOn) = (now.Name, now.Line, now.IsOn);
        OnChanged(nameof(IsOn));   // told each time: a tap has moved the knob by itself
        return this;
    }
}
