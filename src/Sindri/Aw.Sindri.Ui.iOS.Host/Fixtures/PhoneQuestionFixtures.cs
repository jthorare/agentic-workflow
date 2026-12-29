using System.Globalization;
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

    // Two agents that ask: Sindri names the session of the first only, so only its row has the button to the chat.
    internal static string Asking(string asOf) =>
        $$$"""{"rows":[{{{Agent("card_1", "Retry the order export when the bucket is slow", ",\"session\":\"claude-code/ses_1\"")}}},{{{Agent("card_2", "Show the delivery window on the receipt", string.Empty)}}}],"empty":null,"asOf":{{{asOf}}}}""";

    private static string Agent(string card, string title, string session) =>
        $$$"""{"id":"agent-asks:{{{card}}}","kind":"agent-asks","label":"agent · asked you a question","subject":{"kind":"card","id":"{{{card}}}"},"item":null,"title":"{{{title}}}","reason":"The agent asked you a question.","repo":"shop","urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":null,"actions":[],"cli":"x","open":{"route":"card/brd_1/{{{card}}}","label":"Answer in its terminal"{{{session}}}}}""";

    // Six questions, each with a long title, so that the list is longer than the phone.
    internal static string Many(string asOf)
    {
        const string Title = "Move every reader of the customer table to the new address column before the nightly importer runs again?";
        var rows = Enumerable.Range(1, 6).Select(static i => Asks(string.Create(CultureInfo.InvariantCulture, $"{20 + i}"), Title, """["Go on","Wait until the report that another team owns was checked against last night's numbers"]""", takesText: true));
        return $$$"""{"rows":[{{{string.Join(',', rows)}}}],"empty":null,"asOf":{{{asOf}}}}""";
    }

    private static string Asks(string occurrence, string title, string choices, bool takesText = false) =>
        $$$"""{"id":"question:release@3:{{{occurrence}}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{{title}}}","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":{{{(takesText ? "true" : "false")}}},"choices":{{{choices}}}}""";
}
