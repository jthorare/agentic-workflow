using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Failures;

namespace Aw.Sindri.Tests.Graph.Failures;

/// <summary>
/// #4656: a 'run_workflow' step whose called run failed ("SND-GRAPH-102: the called run &lt;id&gt; failed: &lt;that run's error&gt;") gets a sentence too: the run it called
/// failed, with the sentence of the called run's own failure when its code has one, and a fix that opens that run. Any other SND-GRAPH-102 keeps no sentence.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CalledRunFailureTests
{
    private const string OverBudget = "SND-GRAPH-102: the called run budget-child@1:552358708 failed: node 'ask_more' failed: SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask_more' did not start";

    private static readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal) { ["sub"] = "Run workflow" };

    [Fact]
    public void A_step_whose_called_run_failed_says_so_with_the_called_runs_own_reason_and_offers_to_open_that_run()
    {
        var failure = StepFailures.Describe("Run workflow", OverBudget);

        Assert.NotNull(failure);
        Assert.Equal(("SND-GRAPH-102", "Run workflow"), (failure.Code, failure.Step));
        Assert.Equal("The run it called failed. A step didn't start: the run used its whole token budget.", failure.Sentence);
        Assert.Equal(("Open that run", null, null), (failure.FixLabel, failure.FixCommand, failure.SecondaryLabel));
        Assert.Equal(OverBudget, failure.Detail);
    }

    [Theory]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 failed: node 'fetch' failed: SND-HTTP-900: the host did not answer")]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 failed: node 'agent' failed: SND-LAUNCH-003: the agent target 'claude-code' is not installed")]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 failed")]
    public void A_called_run_that_failed_for_a_reason_with_no_sentence_of_its_own_says_only_that_it_failed(string error)
    {
        var failure = StepFailures.Describe("Run workflow", error);

        Assert.Equal(("The run it called failed.", "Open that run"), (failure?.Sentence, failure?.FixLabel));
    }

    [Fact]
    public void A_called_run_that_was_cancelled_says_so()
        => Assert.Equal("The run it called was cancelled.", StepFailures.Describe("Run workflow", "SND-GRAPH-102: the called run nightly@1:7 cancelled")?.Sentence);

    [Fact]
    public void A_called_run_that_was_cancelled_keeps_that_word_when_its_error_has_a_sentence()
    {
        const string Error = "SND-GRAPH-102: the called run nightly@1:7 cancelled: node 'ask_more' failed: SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask_more' did not start";

        Assert.Equal("The run it called was cancelled. A step didn't start: the run used its whole token budget.", StepFailures.Describe("Run workflow", Error)?.Sentence);
    }

    [Fact]
    public void A_called_run_that_failed_because_its_own_called_run_was_cancelled_says_only_that_it_failed()
    {
        const string Error = "SND-GRAPH-102: the called run middle@1:3 failed: node 'sub' failed: SND-GRAPH-102: the called run nightly@1:7 cancelled";

        Assert.Equal("The run it called failed.", StepFailures.Describe("Run workflow", Error)?.Sentence);
    }

    [Fact]
    public void A_called_run_that_itself_called_a_run_that_failed_says_it_once()
    {
        const string Nested = "SND-GRAPH-102: the called run middle@1:3 failed: node 'sub' failed: " + OverBudget;

        Assert.Equal("The run it called failed. A step didn't start: the run used its whole token budget.", StepFailures.Describe("Run workflow", Nested)?.Sentence);
    }

    [Theory]
    [InlineData(OverBudget, "budget-child@1:552358708")]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 failed", "nightly@1:7")]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 cancelled", "nightly@1:7")]
    [InlineData("SND-GRAPH-102: the called run middle@1:3 failed: node 'sub' failed: " + OverBudget, "middle@1:3")]
    public void The_failure_names_the_run_the_step_called_as_its_own_field(string error, string called)
        => Assert.Equal(called, StepFailures.Describe("Run workflow", error)?.CalledRun);   // #4672: the app opens this run and reads no error text for it

    [Fact]
    public void A_runs_error_on_a_step_whose_called_run_failed_names_that_run_too()
        => Assert.Equal("budget-child@1:552358708", StepFailures.ForRun("node 'sub' failed: " + OverBudget, _titles)?.CalledRun);

    [Fact]
    public void A_failure_that_is_not_a_called_runs_end_names_no_called_run()
    {
        var failure = StepFailures.Describe("Check", "SND-CODE-004: InvalidOperationException: the called run nightly@1:7 failed");

        Assert.NotNull(failure);
        Assert.Null(failure.CalledRun);
    }

    [Theory]
    [InlineData("SND-GRAPH-102: the called run nightly@1:7 did not end within 600 seconds (it keeps running; fix: raise 'waitSeconds', or leave 'wait' off)")]
    [InlineData("SND-GRAPH-102: 'Nightly' is not a workflow slug (lowercase letters, digits and '-'; fix: use the name 'sindri workflow list' shows)")]
    public void Another_block_failure_keeps_no_sentence(string error) => Assert.Null(StepFailures.Describe("Run workflow", error));

    [Fact]
    public void A_runs_error_on_a_step_whose_called_run_failed_reads_as_the_sentence_and_keeps_the_whole_text()
    {
        const string RunError = "node 'sub' failed: " + OverBudget;

        var failure = StepFailures.ForRun(RunError, _titles);

        Assert.Equal(("The run it called failed. A step didn't start: the run used its whole token budget.", RunError), (failure?.Sentence, failure?.Detail));
    }
}
