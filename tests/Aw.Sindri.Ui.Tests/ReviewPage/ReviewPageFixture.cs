using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>What the review page tests share: the API's reviews-pr goldens as the served page, a clock at the goldens' "now", and edits of a golden as JSON.</summary>
internal sealed class ReviewPageFixture
{
    internal static readonly Uri Url = new("http://127.0.0.1:7410/");

    internal const string Repo = "acme/api";

    internal const int Number = 2071;

    internal FakeSindriApi Server { get; } = new();

    internal FakeTimeProvider Clock { get; } = new(DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture));

    internal ReviewPanelMemory Memory { get; } = new();

    internal static JsonNode Golden(string scenario) => JsonNode.Parse(GoldenFiles.Api("reviews-pr", scenario))!; // why: the golden is a JSON document

    internal void Serve(string scenario) => Server.ReviewPageAnswer = RouteAnswer.Api("reviews-pr", scenario);

    internal void Serve(JsonNode page) => Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, page.ToJsonString());

    /// <summary>A refusal golden, served with the status it names.</summary>
    internal void Refuse(string scenario) => Server.ReviewPageAnswer = RouteAnswer.Problem("reviews-pr", scenario);

    internal ReviewPageViewModel Page(bool wide = true) => new(Server, Memory, clock: Clock) { IsWide = wide };

    /// <summary>A page that has read the PR once.</summary>
    internal async Task<ReviewPageViewModel> Opened(CancellationToken token, bool wide = true)
    {
        var page = Page(wide);
        await page.Open(Url, Repo, Number, token);
        return page;
    }

    /// <summary>The golden with one JSON edit, opened.</summary>
    internal async Task<ReviewPageViewModel> Opened(string scenario, Action<JsonNode> edit, CancellationToken token, bool wide = true)
    {
        var json = Golden(scenario);
        edit(json);
        Serve(json);
        return await Opened(token, wide);
    }

    // The big diff the virtualization and performance tests serve.
    // The full golden with one open group of `fileTotal` added files, `linesPerFile` lines each.
    internal static string BigDiff(int fileTotal, int linesPerFile)
    {
        var json = Golden("full");
        var files = new JsonArray();
        for (var f = 0; f < fileTotal; f++)
        {
            var patch = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"@@ -0,0 +1,{linesPerFile} @@"));
            for (var l = 1; l <= linesPerFile; l++)
            {
                patch.Append(CultureInfo.InvariantCulture, $"\n+var line{l} = {l};");
            }

            files.Add(new JsonObject
            {
                ["path"] = FilePath(f),
                ["status"] = "added",
                ["previousPath"] = null,
                ["similarity"] = null,
                ["additions"] = linesPerFile,
                ["deletions"] = 0,
                ["patch"] = patch.ToString(),
                ["omitted"] = null,
                ["note"] = null,
                ["url"] = "https://github.com/acme/api/pull/2071/files#diff-" + f.ToString(CultureInfo.InvariantCulture),
            });
        }

        json["diff"]!["fileCount"] = fileTotal;
        json["diff"]!["groups"] = new JsonArray(new JsonObject { ["name"] = "Core", ["folded"] = false, ["files"] = files });
        return json.ToJsonString();
    }

    internal static string FilePath(int file) => string.Create(CultureInfo.InvariantCulture, $"src/Big/F{file:00}.cs");

    /// <summary>Edits the full golden into the #2793 fixture mix: 5 empty panels and 2 ready panels (ci, risk).</summary>
    internal static void ApplyFixtureMix(JsonNode json)
    {
        Dictionary<string, string> empties = new(StringComparer.Ordinal)
        {
            ["requiredChecks"] = "No required checks for this project",
            ["docMap"] = "This PR names no design doc",
            ["testPlan"] = "No test plan rows for the claimed items",
            ["evidence"] = "No evidence found for a1b2c3d",
            ["conversation"] = "No threads yet",
        };
        foreach (var node in json["panels"]!.AsArray()) // why: the golden holds a panels array
        {
            if (node is JsonObject panel && panel["id"]?.GetValue<string>() is { } id && empties.TryGetValue(id, out var text))
            {
                panel["state"] = "empty";
                panel["text"] = text;
            }
        }

        json["strip"] = new JsonArray(
            new JsonObject { ["panel"] = "requiredChecks", ["text"] = "No required checks" },
            new JsonObject { ["panel"] = "docMap", ["text"] = "No doc named" },
            new JsonObject { ["panel"] = "risk", ["text"] = "1 risky file" },
            new JsonObject { ["panel"] = "ci", ["text"] = "1 failing" });
    }

    internal static string FixtureMixJson()
    {
        var json = Golden("full");
        ApplyFixtureMix(json);
        return json.ToJsonString();
    }
}
