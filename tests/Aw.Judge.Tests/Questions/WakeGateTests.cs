using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Questions;
using Aw.Kernel.Testing;
using static Aw.Judge.Tests.Questions.QuestionRun;

namespace Aw.Judge.Tests.Questions;

[Lane(TestLane.Unit)]
public sealed class WakeGateTests
{
    private static string Input(string text, string sender = "teammate") =>
        $$"""{"text":{{System.Text.Json.JsonSerializer.Serialize(text)}},"senderKind":"{{sender}}"}""";

    [Theory]
    [InlineData("""{"type":"ack","from":"worker-1"}""", "drop")]
    [InlineData("""  {"type": "idle_notification"}""", "drop")]
    [InlineData("The build failed on step 3, please look at it", "send")]
    [InlineData("I have a QUESTION about the migration plan", "send")]
    [InlineData("Blocked on the schema review for now", "send")]
    [InlineData("Blocked: waiting for creds from the platform team", "send")]
    [InlineData("CI is red on main since the rebase", "send")]
    [InlineData("Please approve the schema change when you can", "send")]
    [InlineData("Linear: need your decision on the scope", "send")]
    [InlineData("Netlify deploy preview needs your approval", "send")]
    [InlineData("I need your approval before I merge", "send")]
    [InlineData("Cannot proceed without the schema decision", "send")]
    [InlineData("⏳ Planning the next steps...", "drop")]
    [InlineData("Mintlify preview deployment is ready for review", "drop")]
    [InlineData("Linear: ENG-1042 moved to In Progress", "drop")]
    [InlineData("Preview URL updated: https://preview.example.test/pr-88", "drop")]
    [InlineData("ok thanks", "drop")]
    [InlineData("   abcdefghijkl   ", "drop")]
    public async Task Pure_acks_and_very_short_text_drop_and_urgent_words_send_without_a_model(string text, string decision)
    {
        var cli = Cli().Decides("batch", 1);

        var outcome = await new QuestionRun().Ask(WakeGateQuestion.Definition, Input(text), cli);

        AssertPreRule(decision, outcome);
        Assert.Empty(cli.Calls);
    }

    [Fact]
    public async Task Text_no_rule_settles_goes_to_the_model_with_the_message_in_the_prompt()
    {
        var cli = Cli().Decides("batch", 0.9);

        var outcome = await new QuestionRun().Ask(WakeGateQuestion.Definition, Input("abcdefghijklm", "subagent"), cli);

        _ = AssertModel("batch", outcome);
        var call = Assert.Single(cli.Calls);
        Assert.Contains("\"abcdefghijklm\"", call.Question.Prompt, StringComparison.Ordinal);
        Assert.Equal(["send", "batch", "drop"], call.Question.Outputs);
        Assert.Equal(TimeSpan.FromSeconds(10), call.Budget);
    }

    [Theory]
    [InlineData("Fixed the error handling in the parser and the tests pass")]
    [InlineData("All good: 0 tests failed after the refactor")]
    [InlineData("The earlier failed run is explained, no blocker left")]
    [InlineData("Reviewed the approval flow code, it reads fine")]
    [InlineData("Added a question mark handler to the tokenizer")]
    [InlineData("Mintlify preview deployment hit an error on the docs build")]
    [InlineData("\u23f3 Waiting on your approval to proceed")]
    public async Task Incidental_error_words_and_failing_bot_notices_go_to_the_model(string text)
    {
        var cli = Cli().Decides("batch", 0.9);

        var outcome = await new QuestionRun().Ask(WakeGateQuestion.Definition, Input(text, "subagent"), cli);

        _ = AssertModel("batch", outcome);
        _ = Assert.Single(cli.Calls);
    }

    [Fact]
    public async Task An_unsure_model_falls_back_to_batch()
    {
        var outcome = await new QuestionRun().Ask(WakeGateQuestion.Definition, Input("progress on the parser, half done"), Cli().Decides("send", 0.69));

        AssertFallback("batch", outcome);
    }

    [Theory]
    [InlineData("""{"text":"progress on the parser","senderKind":"robot"}""")]
    [InlineData("""{"senderKind":"teammate"}""")]
    [InlineData("""{"text":"progress on the parser"}""")]
    [InlineData("not json")]
    public async Task Input_outside_the_hook_shape_escalates_as_invalid_input(string input)
    {
        var outcome = await new QuestionRun().Ask(WakeGateQuestion.Definition, input, Cli().Decides("send", 1));

        Assert.Equal(new EscalatedOutcome("invalid-input"), outcome);
    }
}
