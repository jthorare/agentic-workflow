using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class PublicTextRulesTests
{
    private static readonly PublicCorpus _corpus = PublicCorpus.From(
    [
        "the board builds a card and reports",
        "see https://docs.example.com/guide and ENG-1",
    ]);

    private static PrivateNames Names()
    {
        var names = new PrivateNames();
        names.AddPerson("Ada Quorble");
        names.Add("gizmoworks-app");
        names.Add("harbor");
        names.Add("main");
        names.AddTicketPrefix("QZX-7");
        return names;
    }

    private static IReadOnlyList<PublicFinding> Check(string text, PublicTextKind kind = PublicTextKind.Other, PrivateNames? names = null) =>
        PublicTextRules.Check([new PublicLine("notes.txt", 3, text, kind)], _corpus, names ?? Names(), static line => line.Contains("made-up-secret", StringComparison.Ordinal));

    [Theory, Trait("Lane", "unit")]
    [InlineData("https://tracker.example.org/x", "link")]
    [InlineData("someone@mail.example.org", "mail address")]
    [InlineData("KWJ-481", "ticket key")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e", "id")]
    [InlineData("@octoperson", "@name")]
    [InlineData("/Users/dev/secret-place", "absolute path")]
    [InlineData("intranet.corp", "host name")]
    [InlineData("10.20.30.40", "address")]
    [InlineData("made-up-secret", "secret")]
    public void A_pattern_or_a_secret_is_rule_3(string text, string what)
    {
        var finding = Assert.Single(Check("card " + text));

        Assert.Equal((3, what, "notes.txt", 3), (finding.Rule, finding.What, finding.Source, finding.Line));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("see https://docs.example.com/guide")]
    [InlineData("as in ENG-2")]
    [InlineData("https://github.com/jthorare/agentic-workflow/pull/1")]
    [InlineData("repo: \"@board.repo@\" at @machine-timezone@")]
    public void What_main_publishes_and_a_setting_pass(string text) => Assert.Empty(Check(text));

    [Theory, Trait("Lane", "unit")]
    [InlineData("Ada Quorble")]
    [InlineData("QUORBLE")]
    [InlineData("gizmoworksApp")]
    [InlineData("thegizmoworksapps")]
    [InlineData("harbor")]
    [InlineData("qzx-12")]
    public void A_private_name_in_any_spelling_is_rule_4(string text) =>
        Assert.Contains(Check("card " + text), static f => f.Rule == 4);

    [Theory, Trait("Lane", "unit")]
    [InlineData("main")]
    [InlineData("harbors")]
    public void A_name_everyone_uses_or_a_short_name_inside_a_word_is_no_private_name(string text) =>
        Assert.DoesNotContain(Check(text), static f => f.Rule == 4);

    [Fact, Trait("Lane", "unit")]
    public void Without_names_rule_4_does_not_run() =>
        Assert.Empty(PublicTextRules.Check([new PublicLine("notes.txt", 1, "card harbor", PublicTextKind.Other)], _corpus, names: null, static _ => false));

    [Theory, Trait("Lane", "unit")]
    [InlineData(PublicTextKind.Docs, 1)]
    [InlineData(PublicTextKind.Board, 1)]
    [InlineData(PublicTextKind.Other, 0)]
    public void A_word_main_does_not_use_is_rule_5_in_docs_and_boards(PublicTextKind kind, int findings) =>
        Assert.Equal(findings, Check("the frobnicator builds", kind).Count(static f => f.Rule == 5));

    [Fact, Trait("Lane", "unit")]
    public void A_finding_never_holds_the_text_that_was_found()
    {
        var found = Check("card Ada Quorble frobnicator KWJ-481", PublicTextKind.Docs);

        Assert.Equal([3, 4, 5], found.Select(static f => f.Rule));
        Assert.All(found, static f => Assert.DoesNotContain("quorble", f.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}
