using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One row of the list beside the picked item. It stays the same row, and so the same button, while its item's words change.</summary>
internal sealed class ListRow(string id, PhoneCommand open) : ObservableObject
{
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets a value indicating whether its item is the picked one.</summary>
    public bool IsOn { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the last answer to it didn't count.</summary>
    public bool IsNotSent { get; private set => Set(ref field, value); }

    /// <summary>Gets the line of a row whose answer didn't count.</summary>
    public static string NotSentText => PhoneLabels.NotSent;

    /// <summary>Gets what VoiceOver reads.</summary>
    public string Spoken { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets what picks its item.</summary>
    public PhoneCommand Open { get; } = open;

    /// <summary>Gets which item it stands for.</summary>
    internal string Id { get; } = id;

    internal void Show(IListed item, bool isOn)
    {
        (Title, Summary, IsOn, IsNotSent) = (item.Title, item.Summary, isOn, item.Why?.Text is not null);
        Spoken = string.Join(", ", new[] { Title, Summary, IsNotSent ? PhoneLabels.NotSent : string.Empty, isOn ? "selected" : string.Empty }.Where(static t => t.Length > 0));
    }
}
