using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One saved computer in the list. It stays the same object while its words and its tap change, so its row on the screen stays too.</summary>
internal sealed class ComputerRow : ObservableObject
{
    /// <summary>The row.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="name">Its name.</param>
    /// <param name="line">Where it is and how it stands.</param>
    /// <param name="tone">The dot's colour.</param>
    /// <param name="open">What a tap does: connect, or edit while the list is being edited.</param>
    internal ComputerRow(ComputerId id, string name, string line, PhoneTone tone, PhoneCommand open)
    {
        (Id, Name, Line, Tone, Open) = (id, name, line, tone, open);
    }

    /// <summary>Gets which computer.</summary>
    internal ComputerId Id { get; }

    /// <summary>Gets its name.</summary>
    public string Name
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets where it is and how it stands.</summary>
    public string Line
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets the dot's colour.</summary>
    public PhoneTone Tone
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what a tap does.</summary>
    public PhoneCommand Open
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what a screen reader says.</summary>
    public string Spoken => $"{Name}, {Line}";

    /// <summary>Takes over what a newer reading of the same computer says, its tap too: that one knows the computer as it is now.</summary>
    /// <param name="now">That reading.</param>
    internal void Take(ComputerRow now)
    {
        (Name, Line, Tone, Open) = (now.Name, now.Line, now.Tone, now.Open);
        OnChanged(nameof(Spoken));
    }
}
