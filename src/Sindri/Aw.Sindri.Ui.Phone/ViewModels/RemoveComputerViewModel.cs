using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Remove a computer, and by default this phone's key line on it.</summary>
internal sealed class RemoveComputerViewModel : ObservableObject
{
    private bool _alsoKey;

    /// <summary>The screen.</summary>
    /// <param name="name">The computer's name.</param>
    /// <param name="hasKey">Whether the computer has this phone's key.</param>
    /// <param name="remove">Removes it, with or without the key line; says what went wrong, or null.</param>
    /// <param name="cancel">What Cancel does.</param>
    internal RemoveComputerViewModel(string name, bool hasKey, Func<bool, Task<string?>> remove, Action cancel)
    {
        (Name, HasKey, _alsoKey) = (name, hasKey, hasKey);
        Remove = new PhoneCommand(async () =>
        {
            Problem = null;
            Problem = await remove(AlsoKey).ConfigureAwait(true);
        });
        Cancel = new PhoneCommand(cancel);
    }

    /// <summary>Gets the computer's name.</summary>
    public string Name { get; }

    /// <summary>Gets the title.</summary>
    public string Title => $"Remove {Name}?";

    /// <summary>Gets a value indicating whether there is a key line to remove.</summary>
    public bool HasKey { get; }

    /// <summary>Gets or sets a value indicating whether the key line goes too.</summary>
    public bool AlsoKey
    {
        get => _alsoKey;
        set => Set(ref _alsoKey, value);
    }

    /// <summary>Gets what went wrong, or null.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether the key line may stay on the computer as things stand.</summary>
    public bool LeavesKey { get; }

    /// <summary>Gets where the key stays.</summary>
    public string KeyPlace { get; } = string.Empty;

    /// <summary>Gets what Remove from this phone only does.</summary>
    public PhoneCommand RemoveHereOnly { get; } = new(static () => { });

    /// <summary>Gets what Remove computer does.</summary>
    public PhoneCommand Remove { get; }

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }
}
