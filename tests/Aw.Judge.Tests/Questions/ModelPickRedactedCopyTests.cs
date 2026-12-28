using System.Text.Json.Nodes;
using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Ports;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Judge.Infrastructure.Redaction;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;
using Aw.Redaction;
using static Aw.Judge.Tests.Questions.ModelPickJson;

namespace Aw.Judge.Tests.Questions;

// model-pick builds its second prompt from a redacted copy of the input, which has to read back as the input.
[Lane(TestLane.Unit)]
public sealed class ModelPickRedactedCopyTests
{
    private static ScriptedProvider Jev() => new(ProviderName.Jev, ContentClass.Brief);

    [Fact]
    public async Task The_withheld_counts_survive_the_real_redactor()
    {
        var jev = Jev().Decides("m1", 0.9);
        var run = new QuestionRun { InputRedactor = new AwInputRedactor(Redactor.Default) };

        var outcome = await run.AskByName(ModelPickQuestion.Name, Input(files: [(".env", "A=1")]), jev);

        Assert.Equal("m1", Assert.IsType<DecidedOutcome>(outcome).Decision);
        Assert.Contains("1 file not shown: 1 secret", Assert.Single(jev.Calls).Question.RedactedPrompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redacted_copy_that_cannot_be_read_escalates_and_asks_no_one()
    {
        var jev = Jev().Decides("m1", 0.9);
        var run = new QuestionRun { InputRedactor = new TextForObjects() };

        var outcome = await run.AskByName(ModelPickQuestion.Name, Input(), jev);

        Assert.Equal("redacted-copy-unreadable", Assert.IsType<EscalatedOutcome>(outcome).ReasonCode);
        Assert.Empty(jev.Calls);
        Assert.Equal("redacted-copy-unreadable", Assert.Single(run.Log.Failures).ReasonCode);
    }

    // Turns every object into a text, so no record reads back from the copy.
    private sealed class TextForObjects : IInputRedactor
    {
        public JsonNode? Redact(JsonNode? input) => input is JsonObject ? JsonValue.Create("[REDACTED]") : input?.DeepClone();
    }
}
