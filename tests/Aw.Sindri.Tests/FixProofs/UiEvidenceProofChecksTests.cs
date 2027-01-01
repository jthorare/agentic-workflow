using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>What a 'ui-evidence run' says about the check: only a full summary of this very script is an answer (issue 7049).</summary>
[Lane(TestLane.Integration)]
public sealed class UiEvidenceProofChecksTests : IDisposable
{
    private const string Script = """{"steps":[]}""";
    private static readonly string _commit = new('b', 40);
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Theory]
    [InlineData(0, "passed", ProofAnswer.Passed)]
    [InlineData(2, "failed", ProofAnswer.Failed)]
    [InlineData(2, "broken", ProofAnswer.Unknown)]
    public async Task The_steps_decide_and_the_deciding_step_gives_the_picture(int exit, string status, ProofAnswer answer)
    {
        var runner = new FakeToolRunner((_, arguments) => Ran(exit, arguments, status));

        var run = await Checks(runner).Run(Script, new Uri("http://127.0.0.1:1001/"), _commit, Token);

        Assert.Equal(answer, run.Answer);
        Assert.Equal([2], run.Picture!.Value.ToArray());
        var call = Assert.Single(runner.Calls);
        Assert.Equal(["--app-build", _commit, "--host", "http://127.0.0.1:1001"], call.Arguments.Skip(3).Take(4), StringComparer.Ordinal);
        Assert.False(File.Exists(call.Environment!["AW_JUDGE_BIN"]));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_home.Path, "proofs", "runs")));
    }

    // the steps as ui-evidence wrote them for a page without the text a check looks for (issue 7612)
    [Fact]
    public async Task A_text_that_an_expect_visible_step_did_not_find_is_a_fail()
    {
        const string steps = """[{"viewport":"desktop","index":1,"action":"goto","target":"/","status":"passed","screenshot":"run/desktop-1-goto.png","pageStatus":200},{"viewport":"desktop","index":2,"action":"expect-visible","target":"Saved settings","status":"failed","screenshot":"run/desktop-2-expect-visible.png","pageStatus":200}]""";
        var runner = new FakeToolRunner((_, arguments) => Ran(2, arguments, "failed", ("steps", steps)));

        var run = await Checks(runner).Run(Script, new Uri("http://127.0.0.1:1001/"), _commit, Token);

        Assert.Equal(ProofAnswer.Failed, run.Answer);
        Assert.Equal("step 2 (expect-visible, desktop) did not show what the check expects", run.Reason);
    }

    [Theory]
    [InlineData("scriptSha256", "\"00\"", "not of this check")]
    [InlineData("invocations", """[{"phase":"selector-repair"}]""", "guess")]
    public async Task A_run_of_another_script_or_with_a_guessed_target_says_nothing(string key, string value, string why)
    {
        var run = await Checks(new FakeToolRunner((_, arguments) => Ran(0, arguments, "passed", (key, value)))).Run(Script, new Uri("http://127.0.0.1:1001/"), _commit, Token);

        Assert.Equal(ProofAnswer.Unknown, run.Answer);
        Assert.Contains(why, run.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2, "failed", """ "pageStatus":500,"pageProblem":"the page answered 500" """, "the page answered 500")]
    [InlineData(2, "failed", """ "pageStatus":503 """, "503")]
    [InlineData(0, "passed", """ "pageStatus":200,"pageProblem":"the page crashed and shows nothing" """, "crashed")]
    [InlineData(2, "failed", """ "other":1 """, "doesn't say what the page answered")]
    public async Task A_step_on_a_page_that_cannot_be_judged_says_nothing(int exit, string status, string page, string why)
    {
        var run = await Checks(new FakeToolRunner((_, arguments) => Ran(exit, arguments, status, page: page))).Run(Script, new Uri("http://127.0.0.1:1001/"), _commit, Token);

        Assert.Equal(ProofAnswer.Unknown, run.Answer);
        Assert.Contains(why, run.Reason, StringComparison.Ordinal);
        Assert.Equal([2], run.Picture!.Value.ToArray());
    }

    [Theory]
    [InlineData(139, "", "ended with 139")]
    [InlineData(4, "ui-evidence: the browser went away", "the browser went away")]
    [InlineData(75, "", "too long")]
    [InlineData(0, "", "can't be read")]
    public async Task A_run_without_a_result_says_why(int exit, string error, string why)
    {
        var run = await Checks(new FakeToolRunner(new ToolRun(ToolOutcome.Exited, exit, string.Empty, error))).Run(Script, new Uri("http://127.0.0.1:1001/"), _commit, Token);

        Assert.Equal(ProofAnswer.Unknown, run.Answer);
        Assert.Contains(why, run.Reason, StringComparison.Ordinal);
    }

    private UiEvidenceProofChecks Checks(FakeToolRunner runner) => new(new FakeSindriHome(_home.Path), "/opt/ui-evidence", runner, new PassThroughScrubber());

    // writes the summary ui-evidence writes: a goto that passes, then a step with 'status' and a picture of its own
    private static ToolRun Ran(int exit, IReadOnlyList<string> arguments, string status, (string Key, string Value)? changed = null, string page = "\"pageStatus\":200")
    {
        var folder = arguments[2];
        _ = Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "1.png"), [1]);
        File.WriteAllBytes(Path.Combine(folder, "2.png"), [2]);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["scriptSha256"] = JsonSerializer.Serialize(FrozenProofCheck.HashOf(Script)),
            ["invocations"] = "[]",
            ["steps"] = $$"""[{"viewport":"desktop","index":1,"action":"goto","status":"passed","pageStatus":200,"screenshot":"{{folder}}/1.png"},{"viewport":"desktop","index":2,"action":"click","status":"{{status}}",{{page}},"screenshot":"{{folder}}/2.png"}]""",
        };
        if (changed is { } other)
        {
            values[other.Key] = other.Value;
        }

        File.WriteAllText(Path.Combine(folder, "summary.json"), "{" + string.Join(',', values.Select(static v => $"\"{v.Key}\":{v.Value}")) + "}");
        return new ToolRun(ToolOutcome.Exited, exit, string.Empty, string.Empty);
    }
}
