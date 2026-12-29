namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One button of a row of them: a column, a board or a place to move to.</summary>
/// <param name="Label">Its words.</param>
/// <param name="IsOn">True for the one that shows.</param>
/// <param name="Open">What a tap does.</param>
internal sealed record PhoneChoice(string Label, bool IsOn, PhoneCommand Open)
{
    /// <summary>Gets what VoiceOver says of it, where the view binds it: the words, unless they hold a drawing that is not to be read.</summary>
    public string Spoken { get; init; } = Label;

    /// <summary>Gets <see cref="Spoken"/>, and for the one that shows that it is picked, as a list row says it: the filled look says nothing aloud.</summary>
    public string Said => IsOn ? Spoken + ", selected" : Spoken;
}
