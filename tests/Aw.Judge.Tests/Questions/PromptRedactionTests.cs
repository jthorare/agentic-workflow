using System.Text.Json.Nodes;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Questions;

// A secret cut at a field's cap no longer matches its rule, so these questions redact before they cut.
[Lane(TestLane.Unit)]
public sealed class PromptRedactionTests
{
    [Theory]
    [InlineData("problem", UntrustedText.BriefCap)]
    [InlineData("turnDiff", UntrustedText.DiffCap)]
    [InlineData("acceptanceCriteria", UntrustedText.FieldCap)]
    public async Task No_piece_of_a_token_across_a_turn_progress_cap_reaches_the_prompt(string field, int cap)
    {
        var input = new JsonObject { ["problem"] = "parser drops comments", ["turnDiff"] = "+x" };
        input[field] = AcrossTheCap(cap);
        var cli = QuestionRun.Cli(ContentClass.Diff).Decides("progressing", 1);

        _ = await new QuestionRun().Ask(TurnProgressQuestion.Definition, input.ToJsonString(), cli);

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Assert.Single(cli.Calls).Question.Prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("brief", UntrustedText.BriefCap)]
    [InlineData("expected", UntrustedText.FieldCap)]
    [InlineData("actual", UntrustedText.FieldCap)]
    [InlineData("rootCause", UntrustedText.FieldCap)]
    [InlineData("checkSummary", UntrustedText.FieldCap)]
    [InlineData("diffStat", UntrustedText.FieldCap)]
    [InlineData("diff", UntrustedText.ResolutionDiffCap)]
    [InlineData("checkSource", UntrustedText.DiffCap)]
    [InlineData("baselineFailure", UntrustedText.FailureCap)]
    public async Task No_piece_of_a_token_across_a_resolution_check_cap_reaches_the_prompt(string field, int cap)
    {
        var input = Resolution("the parser drops comments");
        input[field] = AcrossTheCap(cap);
        var cli = QuestionRun.Cli(ContentClass.Brief).Decides("resolved", 1);

        _ = await new QuestionRun().Ask(ResolutionCheckQuestion.Definition, input.ToJsonString(), cli);

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Assert.Single(cli.Calls).Question.Prompt, StringComparison.Ordinal);
    }

    // bugfix-state computes the digest from the bytes it sent, so redacting for the prompt must not change it.
    [Fact]
    public async Task The_stored_digest_is_of_the_input_as_sent()
    {
        var run = new QuestionRun();
        var cli = QuestionRun.Cli(ContentClass.Brief).Decides("resolved", 1);

        _ = await run.Ask(ResolutionCheckQuestion.Definition, Resolution(SampleSecrets.AnthropicKey).ToJsonString(), cli);
        _ = await run.Ask(ResolutionCheckQuestion.Definition, Resolution(SampleSecrets.GitHubToken).ToJsonString(), cli);

        Assert.NotEqual(run.Log.Decisions[0].InputDigest, run.Log.Decisions[1].InputDigest);
    }

    private static string AcrossTheCap(int cap) => new string('a', cap - 25) + SampleSecrets.AnthropicKey;

    private static JsonObject Resolution(string brief) => new()
    {
        ["brief"] = brief,
        ["expected"] = "kept",
        ["actual"] = "dropped",
        ["rootCause"] = "the lexer",
        ["checkKind"] = "test",
        ["checkSummary"] = "1 passed",
        ["beforePassed"] = false,
        ["afterPassed"] = true,
        ["diffStat"] = "1 file",
    };
}
