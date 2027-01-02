namespace Aw.Sindri.Ui.Phone.Tests.Support;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

/// <summary>What GET /sindri/sessions answers.</summary>
internal static class SessionsJson
{
    internal static string Of(params string[] rows) =>
        $$$"""{"sessions":[{{{string.Join(',', rows)}}}],"recentlyEnded":[],"problems":[],"counts":{"live":{{{rows.Length}}},"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T09:30:00Z"}""";

    internal static string Row(string id, string state, string? lane = null, string provider = "claude-code") =>
        $$$"""{"ref":"{{{provider}}}/{{{id}}}","provider":"{{{provider}}}","providerLabel":"x","id":"{{{id}}}","idKnown":true,"state":"{{{state}}}","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":"sindri","attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":{{{(lane is null ? "null" : $$"""{"team":"shop","lane":"{{lane}}"}""")}}},"launchId":null,"startedAt":null,"since":"2026-01-01T08:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}""";
}
