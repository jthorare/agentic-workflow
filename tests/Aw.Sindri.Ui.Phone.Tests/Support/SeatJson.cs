using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Made-up answers of GET /sindri/board-cards/{card} with the card's seat (docs/teams/linux/seams.md section 2).</summary>
internal static class SeatJson
{
    internal const string Detail = "GET /sindri/board-cards/card_1";
    internal const string Reply = "POST /sindri/boards/cards/card_1/reply";
    internal const string Wake = "POST /sindri/agents/wake";
    internal const string NoAgent = """{"availability":"unavailable","reason":"No agent of this card is running."}""";
    internal const string Terminal = """{"availability":"ready","route":"terminal","target":"t1"}""";

    /// <summary>A seat. <paramref name="more"/> is further fields, each with its comma in front.</summary>
    internal static string Seat(string route = "wake", string state = "none", string occupant = "none", int generation = 4, string more = "") => string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"generation":{{generation}},"occupant":"{{occupant}}","state":"{{state}}","route":"{{route}}","resumable":true,"queued":0,"waiting":[]{{more}}}""");

    /// <summary>The card's answer; without <paramref name="agent"/> it is the answer of a Sindri that has no seat yet.</summary>
    internal static string Card(string reply, string? agent = null, string replies = "") =>
        $$"""{"card":{"version":7},"replies":[{{replies}}],"reply":{{reply}}{{(agent is null ? string.Empty : ",\"agent\":" + agent)}}}""";

    /// <summary>A refusal as Sindri writes it: the code is the title, and `kept` says whether Sindri holds the message.</summary>
    internal static string Refusal(string code, string detail = "made-up detail (fix: made-up fix)", bool? kept = null)
    {
        var held = kept switch
        {
            true => ",\"kept\":true",
            false => ",\"kept\":false",
            null => string.Empty,
        };
        return $$"""{"type":"about:blank","title":"{{code}}","status":409,"detail":"{{detail}}"{{held}}}""";
    }

    internal static string Woke(string outcome, string more = "") => $$"""{"requestId":"x","card":"card_1","outcome":"{{outcome}}","generation":5{{more}}}""";
}
