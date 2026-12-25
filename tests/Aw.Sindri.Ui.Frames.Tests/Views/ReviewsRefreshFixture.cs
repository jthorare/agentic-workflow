using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

internal static class ReviewsRefreshFixture
{
    internal static JsonNode Golden(string scenario) => JsonNode.Parse(GoldenFiles.Api("reviews", scenario))!;   // why: the golden is a JSON document

    internal static RouteAnswer EmptyCache()
    {
        var list = Golden("empty");
        var failure = Golden("github-failing");
        list["freshness"] = failure["freshness"]?.DeepClone();
        list["stale"] = failure["stale"]?.DeepClone();
        list["library"] = Golden("library-unreadable")["library"]?.DeepClone();
        return new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
    }

    internal static RouteAnswer UnreachableLogin()
    {
        var list = Golden("no-login");
        list["loginPrompt"]!["reason"] = JsonValue.Create("unreachable");
        return new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
    }
}
