using System.Text.Json.Nodes;
using Aw.Judge.Core.Config;
using Aw.Judge.Core.Evaluation;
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

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Redacted(cli), StringComparison.Ordinal);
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

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Redacted(cli), StringComparison.Ordinal);
    }

    // choose cuts a fact to the input cap less the mark of the cut, and the question line to a field's cap.
    [Theory]
    [InlineData("fact", ProvidersConfig.DefaultInputCapChars)]
    [InlineData("prompt", UntrustedText.FieldCap)]
    public async Task No_piece_of_a_token_across_a_choose_cap_reaches_the_prompt(string field, int cap)
    {
        var token = AcrossTheCap(cap - 15) + new string('z', 10_000);
        var input = Choose(string.Equals(field, "prompt", StringComparison.Ordinal) ? token : "Which surface changed?", string.Equals(field, "fact", StringComparison.Ordinal) ? token : "a small diff", "only UI files changed");
        var cli = QuestionRun.Cli(ContentClass.Brief).Decides("ui", 0.9);

        _ = await new QuestionRun().AskByName(ChooseQuestion.Name, input, cli);

        Assert.DoesNotContain(SampleSecrets.AnthropicKey[..12], Redacted(cli), StringComparison.Ordinal);
    }

    // A criterion is never cut: one over its limit is refused before any model sees it.
    [Fact]
    public async Task A_criterion_with_a_token_across_its_limit_reaches_no_model()
    {
        var input = Choose("Which surface changed?", "a small diff", AcrossTheCap(ChooseQuestion.MaxCriterionLength));
        var cli = QuestionRun.Cli(ContentClass.Brief).Decides("ui", 0.9);

        var outcome = await new QuestionRun().AskByName(ChooseQuestion.Name, input, cli);

        Assert.Equal("invalid-input", Assert.IsType<EscalatedOutcome>(outcome).ReasonCode);
        Assert.Empty(cli.Calls);
    }

    private static string Choose(string prompt, string fact, string criterion) => new JsonObject
    {
        ["prompt"] = prompt,
        ["state"] = new JsonObject { ["diff"] = fact },
        ["choices"] = new JsonArray(
            new JsonObject { ["name"] = "ui", ["criterion"] = criterion },
            new JsonObject { ["name"] = "api", ["criterion"] = "an HTTP route changed" }),
    }.ToJsonString();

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

    // The prompt Cursor and Jev get; claude and codex keep the one built from the input as sent.
    private static string Redacted(ScriptedProvider cli) => Assert.IsType<string>(Assert.Single(cli.Calls).Question.RedactedPrompt);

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
