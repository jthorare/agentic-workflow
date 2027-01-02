namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A card that left the board.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Line">Its issue or pull request, and the column it was in.</param>
/// <param name="Restore">What puts it back.</param>
internal sealed record PastCard(string Title, string Line, PhoneCommand Restore)
{
    public string Spoken => $"Put back {Title}";
}
