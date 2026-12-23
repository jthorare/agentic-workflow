#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Sindri's answers for the Needs You tab: which decisions wait, in which order.</summary>
internal static class Waits
{
    internal const string Rows = "GET /sindri/needs-you";
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    /// <summary>Lets these decisions wait, each with Decline and Approve. The title of one is "Title of DEC-n".</summary>
    internal static void Decisions(CannedSindri sindri, bool risky, params string[] ids)
    {
        sindri.On(Rows, $$"""{"rows":[{{string.Join(',', ids.Select(id => Row(id, risky)))}}],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[{{string.Join(',', ids.Select(Decision))}}],"empty":null,"asOf":{{AsOf}}}""");
        foreach (var id in ids)
        {
            sindri.On(Answer(id), """{"commandId":"c1","sequence":2}""");
        }
    }

    internal const string NoDecisions = $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""";

    /// <summary>One question that takes typed words, by its run and node.</summary>
    internal static string Question(string at) => $$"""
        {"rows":[{"id":"question:{{at}}","kind":"question","label":"workflow","subject":null,"item":null,"title":"Push it?","reason":"a run asks","repo":null,"urgency":"colour",
        "since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}],"empty":null,"asOf":{{AsOf}}}
        """;

    internal static string Answer(string id) => "POST /sindri/decisions/" + id;

    internal static string Row(string id, bool risky) => $$"""
        {"id":"decision:{{id}}","kind":"decision","label":"decision","subject":{"kind":"decision","id":"{{id}}"},"item":null,"title":"Title of {{id}}","reason":"asked by a session","repo":"demo",
        "urgency":"pulse","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":"Decide","actions":["Decide"],"cli":"x","highRisk":{{(risky ? "true" : "false")}}}
        """;

    internal static string Decision(string id) => $$"""
        {"id":"{{id}}","kind":"accept-request","class":"decision","label":"decision","item":null,"itemVersion":0,"repo":"demo","question":"Push?","options":[
        {"id":"accept","label":"Approve","rejectLike":false,"cli":"x"},{"id":"decline","label":"Decline","rejectLike":true,"cli":"y"}],"recommended":"accept","state":"pending","filedBy":"session:cli",
        "filedAt":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"actions":["Decide"],"cli":"x"}
        """;
}
