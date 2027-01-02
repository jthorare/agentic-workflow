using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One board in the picker.</summary>
/// <param name="id">The board.</param>
/// <param name="name">Its name.</param>
/// <param name="isOn">True for the one that shows.</param>
/// <param name="open">What a tap on it does.</param>
/// <param name="star">What a tap on its star does.</param>
internal sealed class BoardPickRow(string id, string name, bool isOn, PhoneCommand open, PhoneCommand star) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public bool IsOn { get; } = isOn;

    public PhoneCommand Open { get; } = open;

    public PhoneCommand Star { get; } = star;

    /// <summary>Gets a value indicating whether it leads the picker.</summary>
    public bool IsStarred { get; init; }

    /// <summary>Gets how many of its cards wait for the owner, in words; null when none does or nobody knows yet.</summary>
    public string? Waiting
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    public string Spoken => string.Join(", ", new[] { Name, Waiting, IsOn ? "selected" : null }.OfType<string>());

    public string StarSpoken => IsStarred ? $"Remove {Name} from favorites" : $"Add {Name} to favorites";

    /// <summary>Takes over how many cards wait.</summary>
    /// <param name="count">The count, or null while it isn't known.</param>
    internal void ShowWaiting(int? count) => Waiting = CardLabels.Waiting(count ?? 0);
}
