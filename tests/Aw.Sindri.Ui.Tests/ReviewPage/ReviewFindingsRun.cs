using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>A 'pr-review' run of the fixture's pull request, as the workflow routes serve it: the report step's result as PrReviewReportBlock writes it.</summary>
internal static class ReviewFindingsRun
{
    internal const string Id = "pr-review@1:1";

    internal const string Pull = "https://github.com/acme/api/pull/2071";

    internal const string Head = "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678";

    internal static JsonObject Finding(string? path, int? line, string severity, string text) => new()
    {
        ["path"] = path,
        ["line"] = line,
        ["severity"] = severity,
        ["text"] = text,
    };

    /// <summary>The fake serves one run: <paramref name="status"/>, and a result with these findings when it succeeded.</summary>
    internal static void Serve(FakeSindriApi server, string status, string head = Head, string? error = null, Action<JsonObject>? edit = null, params JsonObject[] findings)
    {
        server.WorkflowRunsAnswers["pr-review"] = Ok(new JsonObject
        {
            ["slug"] = "pr-review",
            ["runs"] = new JsonArray(new JsonObject { ["id"] = Id, ["revision"] = 1, ["status"] = status, ["trigger"] = "manual", ["startedAt"] = "2026-01-01T00:00:00Z", ["endedAt"] = null, ["error"] = null }),
        });
        server.WorkflowRunAnswers[Id] = Ok(Run(status, head, error, edit, findings));
        server.StartWorkflowRunAnswer = Ok(new JsonObject { ["run"] = Id, ["status"] = "started", ["reason"] = null });
    }

    private static JsonObject Run(string status, string head, string? error, Action<JsonObject>? edit, JsonObject[] findings)
    {
        var result = new JsonObject
        {
            ["pull"] = Pull,
            ["head"] = head,
            ["moved"] = false,
            ["verdict"] = findings.Length == 0 ? "pass" : "needsChanges",
            ["findings"] = new JsonArray([.. findings.Select(static f => (JsonNode)f.DeepClone())]),
            ["more"] = 0,
            ["unread"] = new JsonArray(),
        };
        edit?.Invoke(result);
        var done = string.Equals(status, "succeeded", StringComparison.Ordinal);
        return new JsonObject
        {
            ["id"] = Id,
            ["slug"] = "pr-review",
            ["revision"] = 1,
            ["status"] = status,
            ["trigger"] = new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject { ["pull"] = Pull } },
            ["outputs"] = null,
            ["error"] = error,
            ["itemId"] = null,
            ["startedAt"] = "2026-01-01T00:00:00Z",
            ["endedAt"] = null,
            ["nodes"] = done ? new JsonArray(new JsonObject { ["node"] = "report", ["itemIndex"] = 0, ["status"] = "succeeded", ["input"] = null, ["output"] = new JsonObject { ["result"] = result }, ["truncated"] = false, ["error"] = null }) : new JsonArray(),
        };
    }

    private static RouteAnswer Ok(JsonObject body) => new(HttpStatusCode.OK, body.ToJsonString());
}
