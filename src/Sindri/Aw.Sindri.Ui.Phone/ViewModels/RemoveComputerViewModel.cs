using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Remove a computer, and by default this phone's key line on it.</summary>
internal sealed class RemoveComputerViewModel : ObservableObject
{
    private bool _alsoKey;

    /// <summary>The screen.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="hasKey">Whether this phone's key may be on the computer.</param>
    /// <param name="remove">Removes it, with or without the key line; says why it stays, or null.</param>
    /// <param name="hereOnly">Takes it off the phone, whatever is known about the key; says why it stays, or null.</param>
    /// <param name="cancel">What Cancel does.</param>
    internal RemoveComputerViewModel(Computer computer, bool hasKey, Func<bool, Task<string?>> remove, Func<Task<string?>> hereOnly, Func<Task> cancel)
    {
        (Name, HasKey, KeyPlace, _alsoKey) = (computer.Name, hasKey, PhoneLabels.KeyPlace(computer), hasKey);
        Remove = new PhoneCommand(() => Try(() => remove(AlsoKey)));
        RemoveHereOnly = new PhoneCommand(() => Try(hereOnly));
        Cancel = new PhoneCommand(cancel);
    }

    /// <summary>Gets what speaks the problem of a press: the same words again change nothing on the screen.</summary>
    internal Action<string> Say { get; init; } = static _ => { };

    /// <summary>Gets the computer's name.</summary>
    public string Name { get; }

    /// <summary>Gets what is said about notifications that may still come from it, or null.</summary>
    public string? AddressNote { get; init; }

    /// <summary>Gets the title.</summary>
    public string Title => $"Remove {Name}?";

    /// <summary>Gets a value indicating whether there may be a key line to remove.</summary>
    public bool HasKey { get; }

    /// <summary>Gets or sets a value indicating whether the key line goes too.</summary>
    public bool AlsoKey
    {
        get => _alsoKey;
        set
        {
            Set(ref _alsoKey, value);
            OnChanged(nameof(LeavesKey));
        }
    }

    /// <summary>Gets what a tapped notification says while this page is up, else empty.</summary>
    public string TapLine
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(HasTapLine));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether there is such a line.</summary>
    public bool HasTapLine => TapLine.Length > 0;

    /// <summary>Gets what went wrong, or null.</summary>
    public string? Problem
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(LeavesKey));
        }
    }

    /// <summary>Gets a value indicating whether the screen says that the key may stay: the switch is off, or the phone doesn't know that every line is gone.</summary>
    public bool LeavesKey => Problem is not null || (HasKey && !AlsoKey);

    /// <summary>Gets where the key stays.</summary>
    public string KeyPlace { get; }

    /// <summary>Gets what Remove from this phone only does.</summary>
    public PhoneCommand RemoveHereOnly { get; }

    /// <summary>Gets what Remove computer does.</summary>
    public PhoneCommand Remove { get; }

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }

    private async Task Try(Func<Task<string?>> removal)
    {
        Problem = null;
        Problem = await removal().ConfigureAwait(true);
        if (Problem is { } why)
        {
            Say(why);
        }
    }
}
