using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One button of a row of them: a column, a board or a place to move to.</summary>
internal sealed class PhoneChoice : ObservableObject
{
    private string? _spoken;

    /// <summary>The button.</summary>
    /// <param name="label">Its words.</param>
    /// <param name="isOn">True for the one that shows.</param>
    /// <param name="open">What a tap does.</param>
    internal PhoneChoice(string label, bool isOn, PhoneCommand open)
    {
        (Label, IsOn, Open) = (label, isOn, open);
    }

    /// <summary>Gets what makes two readings the same button, where a row of them is kept.</summary>
    internal string Key { get; init; } = string.Empty;

    /// <summary>Gets its words.</summary>
    public string Label
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether it is the one that shows.</summary>
    public bool IsOn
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

    /// <summary>Gets what VoiceOver says of it, where the view binds it: the words, unless they hold a drawing that is not to be read.</summary>
    public string Spoken
    {
        get => _spoken ?? Label;
        init => _spoken = value;
    }

    /// <summary>Gets <see cref="Spoken"/>, and for the one that shows that it is picked, as a list row says it: the filled look says nothing aloud.</summary>
    public string Said => IsOn ? Spoken + ", selected" : Spoken;

    /// <summary>Takes over what a newer reading of the same button says.</summary>
    /// <param name="now">That reading.</param>
    internal void Take(PhoneChoice now)
    {
        (Label, _spoken, IsOn, Open) = (now.Label, now._spoken, now.IsOn, now.Open);
        OnChanged(nameof(Spoken));
        OnChanged(nameof(Said));
    }
}
