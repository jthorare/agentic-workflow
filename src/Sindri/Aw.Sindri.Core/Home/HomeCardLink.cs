using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// The one place a decision's board card is resolved (issue 5250). It links only on facts a board already stores: a card bound to the decision's pull request,
/// a session linked to a card, or a card that stands for the decision's issue. It never makes a card identity of its own (issue 5247 owns that); when two
/// cards match, or none does, there is no link.
/// </summary>
public static class HomeCardLink
{
    /// <summary>The link kind of a card on a row.</summary>
    public const string LinkKind = "card";

    /// <summary>The card of a decision.</summary>
    /// <param name="hint">What the decision's source knows of its work, or null.</param>
    /// <param name="cards">The stored cards and session links.</param>
    /// <returns>The card's link id ('card:&lt;card id&gt;'), or null.</returns>
    public static HomeRowId? Resolve(HomeCardHint? hint, IReadOnlyList<HomeCardFact> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        if (hint is null)
        {
            return null;
        }

        var found = Match(cards, static c => c.Session, hint.Session) ?? Match(cards, static c => c.PrimaryPr, hint.PrimaryPr) ?? Match(cards, static c => c.IssueKey, hint.IssueKey);
        return found is not null && HomeRowId.TryFrom("card:" + found, out var id) ? id : null;
    }

    // The one card whose fact equals the hint's; two different cards with it are a conflict the board has to show, so no link.
    private static string? Match(IReadOnlyList<HomeCardFact> cards, Func<HomeCardFact, string?> fact, string? wanted)
    {
        if (string.IsNullOrEmpty(wanted))
        {
            return null;
        }

        var ids = cards.Where(c => string.Equals(fact(c), wanted, StringComparison.OrdinalIgnoreCase)).Select(static c => c.Card).Distinct(StringComparer.Ordinal).Take(2).ToList();
        return ids.Count == 1 ? ids[0] : null;
    }
}
