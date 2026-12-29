using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>One session's pill. It stays the same pill, and so the same button, while its words change: a finger or VoiceOver on it stays there.</summary>
internal sealed class WallPill(string session, PhoneCommand select) : ObservableObject
{
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the colour of its dot.</summary>
    public PhoneTone Tone { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether its pane shows.</summary>
    public bool IsSelected { get; private set => Set(ref field, value); }

    /// <summary>Gets what VoiceOver reads.</summary>
    public string Spoken { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets what shows it.</summary>
    public PhoneCommand Select { get; } = select;

    /// <summary>Gets which session it stands for.</summary>
    internal string Session { get; } = session;

    // why: the dot and the filled look say nothing to VoiceOver, so the words carry both
    internal void Say(string name, string state, PhoneTone tone, bool isSelected)
    {
        (Name, Tone, IsSelected) = (name, tone, isSelected);
        Spoken = string.Join(", ", new[] { name, state, isSelected ? "selected" : string.Empty }.Where(static t => t.Length > 0));
    }
}
