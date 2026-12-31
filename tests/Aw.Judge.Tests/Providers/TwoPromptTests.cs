using System.Net;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Judge.Core.Secrets;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Judge.Tests.Questions;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Judge.Tests.Providers;

// The CLIs that read stdin get the input as sent: a fix that changes a sha256 must not look like no change. Cursor's
// argument and Jev's request get it redacted.
[Lane(TestLane.Unit)]
public sealed class TwoPromptTests
{
    private static readonly string _before = new('a', 64);
    private static readonly string _after = new('b', 64);

    [Fact]
    public async Task Claude_gets_both_hashes_of_a_diff_and_cursor_gets_neither()
    {
        var runner = new FakeProcessRunner()
            .With("claude", new FakeProgram { StandardOutput = "not json" })
            .With("cursor-agent", new FakeProgram { StandardOutput = Providers.Questions.ResultText("""{"decision":"resolved","reasons":[]}""") });
        var redactor = new FakeInputRedactor(_before, _after);
        var evaluator = new QuestionEvaluator(new InMemoryDecisionLog(), redactor, new SequentialIdGenerator(), new FakeTimeProvider(KnownInstants.Epoch), QuestionRun.Json);
        var input = new JsonObject
        {
            ["brief"] = "the pinned hash is wrong",
            ["expected"] = "kept",
            ["actual"] = "dropped",
            ["rootCause"] = "the lock",
            ["checkKind"] = "test",
            ["checkSummary"] = "1 passed",
            ["beforePassed"] = false,
            ["afterPassed"] = true,
            ["diffStat"] = "1 file",
            ["diff"] = $"-sha256={_before}\n+sha256={_after}",
        };

        _ = await evaluator.Evaluate(
            ResolutionCheckQuestion.Definition,
            input.ToJsonString(),
            new EvaluationContext { Providers = [new ClaudeCliProvider(runner), new CursorCliProvider(runner, redactor)] },
            TestContext.Current.CancellationToken);

        var claude = runner.Calls.Single(static c => string.Equals(c.Request.FileName, "claude", StringComparison.Ordinal)).Request.StandardInput;
        var cursor = runner.Calls.Single(static c => string.Equals(c.Request.FileName, "cursor-agent", StringComparison.Ordinal)).Request.Arguments[^1];
        Assert.Contains($"-sha256={_before}\n+sha256={_after}", claude, StringComparison.Ordinal);
        Assert.DoesNotContain(_before, cursor, StringComparison.Ordinal);
        Assert.DoesNotContain(_after, cursor, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Jev_is_skipped_when_redaction_makes_two_criteria_the_same()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"decision":{"type":"choice","choice":"send","confidence":0.9}}}""");
        var secrets = new FakeSecretSource(new Dictionary<SecretName, string> { [SecretName.TypeSafeApiKey] = "jev-test-key" });
        using var provider = new JevProvider(new HttpClient(handler), secrets, new FakeInputRedactor(_before, _after));
        var question = Providers.Questions.Text with
        {
            Criteria = new Dictionary<string, string>(StringComparer.Ordinal) { ["send"] = "pins " + _before, ["batch"] = "pins " + _after },
        };

        var result = await provider.Decide(question, Providers.Questions.Input, Providers.Questions.Budget, TestContext.Current.CancellationToken);

        Assert.IsType<ProviderUnavailable>(result);
        Assert.Empty(handler.Requests);
    }
}
