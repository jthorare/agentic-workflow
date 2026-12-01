using System.Globalization;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteMentionsTests
{
    private static string Show(IReadOnlyList<NoteMention> hits) => string.Join('|', hits.Select(h => string.Create(CultureInfo.InvariantCulture, $"{h.Start}+{h.Length}")));

    private static NoteMention At(string text, string needle, int nth = 0)
    {
        var at = -1;
        for (var i = 0; i <= nth; i++)
        {
            at = text.IndexOf(needle, at + 1, StringComparison.Ordinal);
        }

        return new NoteMention(at, needle.Length);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_title_matches_whole_words_in_any_case()
    {
        const string text = "Alpha is first; alpha again; alphabet no; xAlpha no; Alpha-like yes.";

        var shown = Show(NoteMentions.Find(text, "Alpha", []));

        Assert.True(shown == "0+5|16+5|53+5", $"hits were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void An_alias_matches_too_and_the_longer_name_wins_where_two_overlap()
    {
        const string text = "the sync worker and sync";

        var shown = Show(NoteMentions.Find(text, "Sync worker", ["sync"]));

        Assert.True(shown == "4+11|20+4", $"hits were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_name_inside_a_link_or_code_is_not_a_mention()
    {
        const string text = "[[Alpha]] and [[x|Alpha]] and `Alpha` and\n```\nAlpha\n```\nAlpha";

        var shown = Show(NoteMentions.Find(text, "Alpha", []));

        Assert.True(shown == "56+5", $"hits were '{shown}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mention_that_matches_exactly_becomes_a_bare_link()
    {
        const string text = "Say Alpha now";

        var linked = NoteMentions.Link(text, At(text, "Alpha"), "Alpha");

        Assert.True(linked == "Say [[Alpha]] now", $"text was '{linked}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mention_in_other_case_keeps_its_words_as_the_alias()
    {
        const string text = "say alpha now, alpha later";

        var linked = NoteMentions.Link(text, At(text, "alpha", 1), "Alpha");

        Assert.True(linked == "say alpha now, [[Alpha|alpha]] later", $"text was '{linked}' (Part of #3036)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_the_chosen_mention_is_linked()
    {
        const string text = "Alpha and Alpha";

        var linked = NoteMentions.Link(text, At(text, "Alpha", 1), "Alpha");

        Assert.True(linked == "Alpha and [[Alpha]]", $"text was '{linked}' (Part of #3036)");
    }
}
