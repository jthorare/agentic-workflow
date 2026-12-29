using System.Net;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Questions;
using Aw.Judge.Core.Secrets;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Judge.Tests.Questions;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Providers;

// The names a prompt carries on one line are cut at the field's cap: redacted first, or the piece reaches Jev.
[Lane(TestLane.Unit)]
public sealed class JevCutNamesRedactionTests
{
    private static readonly string _name = new string('a', UntrustedText.FieldCap - 25) + SampleSecrets.AnthropicKey;

    [Theory]
    [InlineData("step")]
    [InlineData("path")]
    public async Task No_piece_of_a_token_across_a_model_pick_cap_leaves_the_machine(string field)
    {
        var input = new JsonObject
        {
            ["step"] = string.Equals(field, "step", StringComparison.Ordinal) ? _name : "draft the parser",
            ["kind"] = "draft",
            ["brief"] = "a small change",
            ["files"] = new JsonArray(new JsonObject { ["path"] = string.Equals(field, "path", StringComparison.Ordinal) ? _name : "src/a.cs", ["text"] = "x" }),
            ["candidates"] = new JsonArray(new JsonObject { ["key"] = "m1", ["model"] = "small", ["tier"] = "cheap" }),
        };
        var handler = Answering("m1");
        using var jev = Jev(handler);

        _ = await new QuestionRun().AskByName(ModelPickQuestion.Name, input.ToJsonString(), jev);

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Assert.Single(handler.Requests).Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("afterScreenshot")]
    [InlineData("baselineScreenshot")]
    public async Task No_piece_of_a_token_across_a_screenshot_name_cap_leaves_the_machine(string field)
    {
        var input = new JsonObject { ["afterScreenshot"] = "after.png", ["evidenceDir"] = "/evidence" };
        input[field] = _name + ".png";
        var handler = Answering("looks-right");
        using var jev = Jev(handler);
        var run = new QuestionRun { ImageReader = QuestionRun.ReaderWith("/evidence", "after.png", _name + ".png") };

        _ = await run.Ask(VisualCritiqueQuestion.Definition, input.ToJsonString(), jev);

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Assert.Single(handler.Requests).Body, StringComparison.Ordinal);
    }

    private static FakeHttpHandler Answering(string choice) => FakeHttpHandler.Answering(
        HttpStatusCode.OK, $$$"""{"answers":{"decision":{"type":"choice","choice":"{{{choice}}}","confidence":0.9}}}""");

    private static JevProvider Jev(FakeHttpHandler handler) => new(
        new HttpClient(handler),
        new FakeSecretSource(new Dictionary<SecretName, string> { [SecretName.TypeSafeApiKey] = "jev-test-key" }),
        new FakeInputRedactor());
}
