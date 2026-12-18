using System.Net;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Batching;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Secrets;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Providers;

/// <summary>TypeSafe Jev 1.16 LTSafe capabilities: model id, 262k long-context header, Box questions, and US-only region routing.</summary>
[Lane(TestLane.Unit)]
public sealed class Jev116CapabilitiesTests
{
    private const string Key = "jev-test-key";

    [Fact]
    public void Jev_model_is_1_16_ltsafe_and_long_context_cap_is_640k()
    {
        Assert.Equal("jev-1.16.0", JevModel.Id);
        Assert.Equal("jev-1.16.0", JevProvider.Model);
        Assert.Equal(640_000, ProvidersConfig.MaxInputCapChars);
    }

    [Fact]
    public async Task Box_question_serializes_as_box_and_parses_coordinates()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"btn":{"type":"box","box":{"top":0.1,"left":0.2,"bottom":0.4,"right":0.8},"confidence":0.91}}}""");
        using var provider = Provider(handler);
        var question = new BoxBatchQuestion("btn", "Locate the primary submit button");

        var result = await provider.Batch(new BatchRequest(new JsonObject { ["page"] = "review" }, [question], TimeSpan.FromSeconds(5)), TestContext.Current.CancellationToken);

        var decided = Assert.IsType<BatchDecided>(result);
        var box = Assert.IsType<BoxBatchAnswer>(decided.Answers["btn"]);
        Assert.Equal((0.1, 0.2, 0.4, 0.8, 0.91), (box.Top, box.Left, box.Bottom, box.Right, box.Confidence));
        var (_, body) = Assert.Single(handler.Requests);
        Assert.Equal("box", JsonNode.Parse(body)!["questions"]!["btn"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task Long_context_header_is_sent_only_above_the_64k_standard_threshold()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"q":{"type":"noul","noul":0.5}}}""");
        using var provider = Provider(handler);
        var question = new NoulBatchQuestion("q", "Is this risky?");

        _ = await provider.Batch(new BatchRequest(new JsonObject { ["diff"] = new string('x', 500) }, [question], TimeSpan.FromSeconds(5)), ProvidersConfig.MaxInputCapChars, TestContext.Current.CancellationToken);
        _ = await provider.Batch(new BatchRequest(new JsonObject { ["diff"] = new string('x', 200_000) }, [question], TimeSpan.FromSeconds(5)), ProvidersConfig.MaxInputCapChars, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
        Assert.False(handler.Requests[0].Request.Headers.Contains("TypeSafe-Danger-Zone-Long-Context"));
        Assert.True(handler.Requests[1].Request.Headers.TryGetValues("TypeSafe-Danger-Zone-Long-Context", out var values));
        Assert.Equal("true", Assert.Single(values));
    }

    [Fact]
    public async Task Decide_sends_long_context_header_only_above_the_64k_standard_threshold()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"decision":{"type":"choice","choice":"batch","confidence":0.9}}}""");
        using var provider = Provider(handler);
        var question = Questions.Text with { InputCapChars = ProvidersConfig.MaxInputCapChars };

        _ = await provider.Decide(question, new JsonObject { ["brief"] = new string('x', 500) }, Questions.Budget, TestContext.Current.CancellationToken);
        _ = await provider.Decide(question, new JsonObject { ["brief"] = new string('x', 200_000) }, Questions.Budget, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
        Assert.False(handler.Requests[0].Request.Headers.Contains("TypeSafe-Danger-Zone-Long-Context"));
        Assert.True(handler.Requests[1].Request.Headers.TryGetValues("TypeSafe-Danger-Zone-Long-Context", out var values));
        Assert.Equal("true", Assert.Single(values));
    }

    [Fact]
    public void Region_us_routes_to_us_typesafe_endpoint_when_no_loopback_url_is_set()
    {
        var warnings = new List<string>();

        var us = JevEndpoint.Resolve(value: null, warnings.Add, region: "us");
        var loopback = JevEndpoint.Resolve("http://127.0.0.1:8080/v1/systemone", warnings.Add, region: "us");

        Assert.Equal("https://api.us.typesafe.ai/v1/systemone", us?.ToString());
        Assert.Equal("http://127.0.0.1:8080/v1/systemone", loopback?.ToString());
        Assert.Empty(warnings);
    }

    private static JevProvider Provider(FakeHttpHandler handler) =>
        new(new HttpClient(handler), new FakeSecretSource(new Dictionary<SecretName, string> { [SecretName.TypeSafeApiKey] = Key }), new FakeInputRedactor());
}
