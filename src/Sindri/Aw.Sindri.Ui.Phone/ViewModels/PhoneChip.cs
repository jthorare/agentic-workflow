namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One coloured label of a card.</summary>
/// <param name="Text">What it says.</param>
/// <param name="Tone">Its colour.</param>
internal sealed record PhoneChip(string Text, PhoneTone Tone)
{
    /// <summary>Gets a value indicating whether the card's row in the list says it too, and not only its page.</summary>
    public bool InRow { get; init; } = true;

    /// <summary>Gets a value indicating whether it is green.</summary>
    public bool IsOk => Tone == PhoneTone.Ok;

    /// <summary>Gets a value indicating whether it is the app's colour.</summary>
    public bool IsPrimary => Tone == PhoneTone.Primary;

    /// <summary>Gets a value indicating whether it is orange.</summary>
    public bool IsWarning => Tone == PhoneTone.Warning;

    /// <summary>Gets a value indicating whether it is red.</summary>
    public bool IsError => Tone == PhoneTone.Error;
}
