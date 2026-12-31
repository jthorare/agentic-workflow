using System.Net;
using System.Text.Json.Nodes;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Judge.Core.Secrets;
using Aw.Judge.Infrastructure.Providers;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Providers;

// A provider that must shorten a prompt shortens the untrusted text inside a fence: the closing tag, the question and
// the reply instruction stay.
[Lane(TestLane.Unit)]
public sealed class PromptCutTests
{
    private const string Ask = "Is this safe?\nReply {\"decision\":\"send\"}.";

    private readonly FakeProcessRunner _runner = new();

    [Fact]
    public async Task Cursor_keeps_the_closing_tag_and_the_question_of_a_resolution_check_with_a_long_diff()
    {
        var input = new ResolutionCheckInput(
            "the parser drops comments", "kept", "dropped", "the lexer", CheckKind.Test, "1 passed",
            BeforePassed: false, AfterPassed: true, "1 file", Diff: "diff --git a/src/a b/src/a\n" + new string('d', 40_000));

        var prompt = await CursorPrompt(ResolutionCheckQuestion.Definition.ToRef(input));

        Assert.Contains("\n</diff>\nDoes the passing check", prompt, StringComparison.Ordinal);
        Assert.Contains("Reply {\"decision\":\"unresolved\"", prompt, StringComparison.Ordinal);
        Assert.Contains("[truncated", prompt, StringComparison.Ordinal);
        Assert.Contains("the parser drops comments\n</brief>", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cursor_keeps_the_question_of_an_image_question_with_a_long_fenced_text()
    {
        _ = _runner.With("cursor-agent", new FakeProgram { StandardOutput = Questions.ResultText("""{"decision":"ok"}""") });
        var question = Questions.Image with { Prompt = Fenced(new string('p', 40_000)), Fences = true };
        var evidence = Path.Combine(Path.GetTempPath(), "judge-evidence");

        _ = await new CursorCliProvider(_runner, new FakeInputRedactor()).Decide(question, Questions.Evidence(evidence), Questions.Budget, TestContext.Current.CancellationToken);

        Assert.Contains("\n</brief>\n" + Ask, Assert.Single(_runner.Calls).Request.Arguments[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cursor_keeps_the_question_of_an_ask_check_whose_text_has_no_fence()
    {
        var question = AskCheckQuestion.Definition.ToRef(new AskCheckInput(new string('t', 40_000)));

        var prompt = await CursorPrompt(question);

        Assert.Contains("Was the agent's next step already authorized", prompt, StringComparison.Ordinal);
        Assert.Contains("[truncated", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Jev_keeps_the_closing_tag_and_the_question_when_the_instructions_are_over_half_the_cap()
    {
        var handler = FakeHttpHandler.Answering(HttpStatusCode.OK, """{"answers":{"decision":{"type":"choice","choice":"send","confidence":0.9}}}""");
        var secrets = new FakeSecretSource(new Dictionary<SecretName, string> { [SecretName.TypeSafeApiKey] = "jev-test-key" });
        using var provider = new JevProvider(new HttpClient(handler), secrets, new FakeInputRedactor());
        var question = Questions.Text with { Prompt = Fenced(new string('p', 40_000)), Fences = true, InputCapChars = 20_000 };

        _ = await provider.Decide(question, Questions.Input, Questions.Budget, TestContext.Current.CancellationToken);

        var sent = JsonNode.Parse(Assert.Single(handler.Requests).Body)!["questions"]!["decision"]!["instructions"]!.GetValue<string>();   // why: the provider always sends this question
        Assert.EndsWith("\n</brief>\n" + Ask, sent, StringComparison.Ordinal);
        Assert.InRange(sent.Length, 9_000, 10_000);
    }

    private static string Fenced(string text) => $"Judge the text inside <brief>.\n<brief>\n{text}\n</brief>\n{Ask}";

    private async Task<string> CursorPrompt(QuestionRef question)
    {
        _ = _runner.With("cursor-agent", new FakeProgram { StandardOutput = Questions.ResultText("""{"decision":"send"}""") });
        _ = await new CursorCliProvider(_runner, new FakeInputRedactor()).Decide(question, Questions.Input, Questions.Budget, TestContext.Current.CancellationToken);
        return Assert.Single(_runner.Calls).Request.Arguments[^1];
    }
}
