using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A connect that stopped: what happened and one next step.</summary>
internal sealed class FailureViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="name">The computer's name.</param>
    /// <param name="card">What it says.</param>
    /// <param name="act">What a button does.</param>
    /// <param name="back">What Computers does.</param>
    internal FailureViewModel(string name, FailureCard card, Func<FailureAction, Task> act, Action back)
    {
        (Name, Card, Back) = (name, card, new PhoneCommand(back));
        Buttons = [.. card.Buttons.Select(b => new FailureChoice(b, new PhoneCommand(() => act(b.Action))))];
    }

    /// <summary>Gets the computer's name.</summary>
    public string Name { get; }

    /// <summary>Gets what the screen says.</summary>
    internal FailureCard Card { get; }

    /// <summary>Gets the mark.</summary>
    public string Mark => Card.Mark;

    /// <summary>Gets the mark's colour.</summary>
    public PhoneTone Tone => Card.Tone;

    /// <summary>Gets what happened.</summary>
    public string Title => Card.Title;

    /// <summary>Gets the paragraphs.</summary>
    public IReadOnlyList<string> Lines => Card.Lines;

    /// <summary>Gets the line to type on the computer, or null.</summary>
    public string? Code => Card.Code;

    /// <summary>Gets what the last copy came to, or null before one.</summary>
    public string? Note
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>Gets the buttons.</summary>
    public IReadOnlyList<FailureChoice> Buttons { get; }

    /// <summary>Gets what Computers does.</summary>
    public PhoneCommand Back { get; }
}
