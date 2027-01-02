using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Made-up workflow questions, and what becomes of an answer to one.</summary>
internal static class PhoneQuestionFixtures
{
    // An answer Sindri refused, with its reason on the card of its question.
    internal static HomeViewModel Refused(HomeViewModel home, string why)
    {
        foreach (var needsYou in home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>())
        {
            needsYou.Cards[0].Why.Text = why;
        }

        return home;
    }

    // Words typed for a question that changed since.
    internal static HomeViewModel Changed(HomeViewModel home)
    {
        foreach (var needsYou in home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>())
        {
            needsYou.Cards[1].Reply = "The test store, then wait a day";
            needsYou.Cards[1].Draft.Flag(changed: true);
        }

        return home;
    }

    // Two workflow questions: three short choices, and four that also takes words.
    internal static string Offers(string asOf) =>
        $$$"""{"rows":[{{{Asks("12", "Ship the release today?", """["yes","not yet","no"]""")}}},{{{Asks("13", "Which store gets the fix first?", """["The test store","One region","All regions, but only after the night run has passed twice in a row and the error rate stayed under one percent for a full day","None"]""", takesText: true)}}}],"empty":null,"asOf":{{{asOf}}}}""";

    // The question of the sample board's first card, which its run asks.
    internal static string OfCard(string asOf) =>
        $$$"""{"rows":[{{{Asks("1", "The migration drops a column that two reports still read. Go on?", """["Go on","Stop"]""", takesText: true, workflow: "build@1")}}}],"empty":null,"asOf":{{{asOf}}}}""";

    // The second question with its box open, and picked: beside the list only the picked one shows.
    internal static HomeViewModel Writing(HomeViewModel home)
    {
        foreach (var needsYou in home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>())
        {
            needsYou.Cards[1].Write.Execute(parameter: null);
            needsYou.Panes.Lead(needsYou.Cards[1].Id);
        }

        return home;
    }

    private static string Asks(string occurrence, string title, string choices, bool takesText = false, string workflow = "release@3") =>
        $$$"""{"id":"question:{{{workflow}}}:{{{occurrence}}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{{title}}}","reason":"The workflow {{{workflow.Split('@')[0]}}} asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":{{{(takesText ? "true" : "false")}}},"choices":{{{choices}}}}""";
}
