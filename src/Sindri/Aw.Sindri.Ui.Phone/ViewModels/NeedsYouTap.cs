namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a person tapped: which answer, on which card as it was shown.</summary>
/// <param name="Row">The row's <see cref="NeedsYouCard.Id"/>.</param>
/// <param name="Card">The card's <see cref="NeedsYouCard.Key"/>: everything it showed.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Choice">The words of the answer.</param>
/// <param name="AsksOwner">Whether the phone's owner has to confirm it.</param>
internal sealed record NeedsYouTap(string Row, string Card, string Title, string Choice, bool AsksOwner);
