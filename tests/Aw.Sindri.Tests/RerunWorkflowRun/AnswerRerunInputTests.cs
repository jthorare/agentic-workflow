using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Features.RerunWorkflowRun;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>The input of the re-run an answer starts: the plan and the note, within the 16,000 characters a re-run takes.</summary>
[Lane(TestLane.Unit)]
public sealed class AnswerRerunInputTests
{
    private const string Said = "[The plan was cut here to fit; the rest is not included.]";

    private static readonly JsonSerializerOptions _asRead = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public void A_short_plan_and_note_are_kept_whole()
    {
        var input = JsonNode.Parse(AnswerRerunInput.Build("the plan", "the reason"))!;

        Assert.Equal("the plan", input["plan"]!.GetValue<string>());
        Assert.Equal("the reason", input["reason"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("x")]
    [InlineData("\n")]
    [InlineData("\U0001F600")]
    public void A_long_plan_is_cut_and_says_so_and_the_note_is_kept(string unit)
    {
        var input = AnswerRerunInput.Build(string.Concat(Enumerable.Repeat(unit, 20_000)), "keep the old column");

        var parsed = JsonNode.Parse(input)!;
        Assert.True(parsed.ToJsonString(_asRead).Length <= 16_000);
        Assert.True(parsed.ToJsonString(_asRead).Length > 15_900);
        Assert.EndsWith(Said, parsed["plan"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("keep the old column", parsed["reason"]!.GetValue<string>());
    }

    [Fact]
    public void A_note_at_its_own_limit_is_cut_too_and_both_say_so()
    {
        var parsed = JsonNode.Parse(AnswerRerunInput.Build(new string('p', 20_000), new string('r', 16_000)))!;

        Assert.True(parsed.ToJsonString(_asRead).Length <= 16_000);
        Assert.Equal(Said, parsed["plan"]!.GetValue<string>());
        Assert.EndsWith("[The reason was cut here to fit; the rest is not included.]", parsed["reason"]!.GetValue<string>(), StringComparison.Ordinal);
    }
}
