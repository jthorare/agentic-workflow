using System.Globalization;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a card's buttons call it aloud: its title, cut short, and a number where two cards would sound the same.</summary>
internal sealed class CardName(string title) : ObservableObject
{
    private const int Longest = 60;

    public string Text { get; private set => Set(ref field, value); } = Short(title);

    /// <summary>Numbers the cards of one page whose names are the same.</summary>
    /// <param name="cards">The cards in the order they show.</param>
    internal static void Tell(IEnumerable<NeedsYouCard> cards)
    {
        foreach (var alike in cards.GroupBy(static c => Short(c.Title), StringComparer.Ordinal))
        {
            var several = alike.Skip(1).Any();
            var number = 0;
            foreach (var card in alike)
            {
                card.About.Text = several ? string.Create(CultureInfo.InvariantCulture, $"{alike.Key}, {++number}") : alike.Key;
            }
        }
    }

    // by whole characters as a person sees them, so that no emoji is cut in half
    private static string Short(string text)
    {
        var seen = new StringInfo(text);
        return seen.LengthInTextElements <= Longest ? text : seen.SubstringByTextElements(0, Longest);
    }
}
