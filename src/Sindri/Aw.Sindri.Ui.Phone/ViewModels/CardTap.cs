using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a tap on one reply's button is doing, and what came of it. It is said where that button stands.</summary>
internal sealed class CardTap : ObservableObject
{
    /// <summary>Gets the words, or null.</summary>
    public string? Said
    {
        get;
        private set
        {
            Set(ref field, value);
            Split();
        }
    }

    /// <summary>Gets the words while the computer has not answered, for a button whose answer is said elsewhere.</summary>
    public string? Doing => Busy ? Said : null;

    /// <summary>Gets the words once it has.</summary>
    public string? Answer => Busy ? null : Said;

    /// <summary>Gets a number that rises each time the words should be in view.</summary>
    public int Stamp { get; private set => Set(ref field, value); }

    /// <summary>Gets or sets a value indicating whether the computer has not answered.</summary>
    public bool Busy
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsButton));
            Split();
        }
    }

    /// <summary>Gets or sets a value indicating whether the reply no longer waits, so only the words are left of it.</summary>
    public bool Gone
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsButton));
        }
    }

    /// <summary>Gets a value indicating whether the reply's button shows.</summary>
    public bool ShowsButton => !Busy && !Gone;

    /// <summary>Says these words, or nothing.</summary>
    /// <param name="words">The words.</param>
    public void Say(string? words)
    {
        Said = words;
        Show();
    }

    /// <summary>Asks for the words to be in view, after the page changed around them.</summary>
    public void Show() => Stamp++;

    private void Split()
    {
        OnChanged(nameof(Doing));
        OnChanged(nameof(Answer));
    }
}
