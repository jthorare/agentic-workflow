using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card whose run waits on a question, and the run that serves the question (issue 6351).</summary>
internal static class CardQuestionSamples
{
    public const string Run = "card-plan@1:3";
    public const string Question = "Build it as planned?";

    public static BoardCardView Waiting(string run = Run, string column = "In Progress") =>
        BoardSamples.Card("crd_1", column, "Plan the export") with
        {
            LatestRun = new BoardCardRunSummaryView(run, "card-plan", "waiting", Error: null, BoardSamples.Noon, EndedAt: null, Question),
        };

    public static void Serve(FakeSindriApi server, string run = Run, int ask = 4, params string[] choices)
    {
        var served = new JsonObject
        {
            ["id"] = run,
            ["slug"] = "card-plan",
            ["revision"] = 1,
            ["status"] = "waiting",
            ["trigger"] = null,
            ["outputs"] = null,
            ["error"] = null,
            ["itemId"] = null,
            ["startedAt"] = "2026-01-01T00:01:00Z",
            ["endedAt"] = null,
            ["nodes"] = new JsonArray(new JsonObject
            {
                ["node"] = "ask",
                ["itemIndex"] = 0,
                ["status"] = "waiting",
                ["input"] = null,
                ["output"] = null,
                ["error"] = null,
                ["truncated"] = false,
                ["question"] = new JsonObject
                {
                    ["question"] = Question,
                    ["choices"] = new JsonArray([.. (choices.Length > 0 ? choices : ["build", "revise", "stop"]).Select(static c => JsonValue.Create(c))]),
                    ["recommended"] = "build",
                    ["ask"] = ask,
                },
            }),
        };
        server.WorkflowRunAnswers[run] = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
    }

    /// <summary>Changes the steps of the run being served.</summary>
    public static void Edit(FakeSindriApi server, Action<JsonArray> nodes)
    {
        var served = JsonNode.Parse(server.WorkflowRunAnswers[Run].Body)!;   // why: what Serve wrote
        nodes(served["nodes"]!.AsArray());
        server.WorkflowRunAnswers[Run] = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
    }
}
