using System.Net;
using System.Text.Json;
using Aw.Context.Testing.Map;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>
/// #4674 (decision D1): the anchor refusals (SND-CONTEXT-003 and -037) as served RFC 9457 problems on the four routes that resolve an anchor. A secret in a node label never
/// leaves in the body, the detail or a choice label, and the keys stay as stored because a key is what the next ask sends back.
/// </summary>
public sealed class ContextAnchorErrorBodyApiTests
{
    private const string Unknown = "tab groups zzz";

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("history")]
    [InlineData("lenses")]
    [InlineData("code")]
    [InlineData("map")]
    public async Task A_name_shared_by_two_nodes_is_a_409_whose_body_holds_no_secret_and_whose_candidates_keep_raw_keys(string route)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Seeded(ct);
        string[] anchors = route == "lenses" ? [AnchorSecretMap.Shared, AnchorSecretMap.Other] : [AnchorSecretMap.Shared];

        var answer = await host.Http.Ask(Get(Url(route, anchors), Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.Conflict, "SND-CONTEXT-037"), (answer.Status, answer.Code));
        Assert.DoesNotContain(ContextMcpTests.PlantedSecret, answer.Body, StringComparison.Ordinal);
        Assert.Equal(AnchorSecretMap.Keys, Strings(answer.Body, "candidates"), StringComparer.Ordinal);   // why: D1, a key stays as stored
        var labels = ChoiceLabels(answer.Body);
        Assert.Equal(2, labels.Count);
        Assert.All(labels, l => Assert.StartsWith("Tab groups", l, StringComparison.Ordinal));
        Assert.False(string.IsNullOrEmpty(JsonDocument.Parse(answer.Body).RootElement.GetProperty("detail").GetString()), "the problem has a detail");
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("history")]
    [InlineData("lenses")]
    [InlineData("code")]
    [InlineData("map")]
    public async Task An_unknown_name_is_a_404_whose_body_holds_no_secret_and_whose_suggestions_keep_raw_keys(string route)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Seeded(ct);
        string[] anchors = route == "lenses" ? [Unknown, "nope zzz"] : [Unknown];

        var answer = await host.Http.Ask(Get(Url(route, anchors), Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.NotFound, "SND-CONTEXT-003"), (answer.Status, answer.Code));
        Assert.DoesNotContain(ContextMcpTests.PlantedSecret, answer.Body, StringComparison.Ordinal);
        Assert.Contains(AnchorSecretMap.Keys[0], Strings(answer.Body, "suggestedAnchors"), StringComparer.Ordinal);   // why: D1, a key stays as stored
        Assert.Contains(ChoiceLabels(answer.Body), l => l.StartsWith("Tab groups", StringComparison.Ordinal));
    }

    private static async Task<GoldenHost> Seeded(CancellationToken ct)
    {
        var host = await ContextMapApiTests.Approved(sessions: true, ct);
        await ContextMapApiTests.Import(host, AnchorSecretMap.WriteTo(host.Home));
        return host;
    }

    private static string Url(string route, string[] anchors) =>
        $"/sindri/context/{route}?" + string.Join('&', anchors.Select(a => "anchor=" + Uri.EscapeDataString(a)));

    private static List<string> Strings(string body, string member) =>
        [.. JsonDocument.Parse(body).RootElement.GetProperty(member).EnumerateArray().Select(e => e.GetString()!)];

    private static List<string> ChoiceLabels(string body) =>
        [.. JsonDocument.Parse(body).RootElement.GetProperty("choices").EnumerateArray().Select(e => e.GetProperty("label").GetString()!)];
}
