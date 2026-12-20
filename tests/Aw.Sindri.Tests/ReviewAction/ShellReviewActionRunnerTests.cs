using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Reviews;

namespace Aw.Sindri.Tests.ReviewAction;

/// <summary>The real shell with a hostile branch name (#5525 R3): the quoted value prints as text and nothing it holds runs.</summary>
[Lane(TestLane.Integration)]
public sealed class ShellReviewActionRunnerTests
{
    [Fact]
    public async Task A_branch_that_holds_shell_syntax_prints_as_text_and_runs_nothing()
    {
        var marker = Path.Combine(Path.GetTempPath(), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"aw-r3-{Environment.ProcessId}-{Environment.TickCount64}"));
        var head = $"x'; touch {marker}; echo '$(touch {marker})";
        var script = ReviewActionScript.Build("printf %s {head}", new Dictionary<string, string>(StringComparer.Ordinal) { ["head"] = head });

        var run = await new ShellReviewActionRunner(new ProcessToolRunner()).Run(script, TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ReviewActionEnd.Exited, run.End);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(head, run.Output);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task A_non_zero_exit_is_reported()
    {
        var run = await new ShellReviewActionRunner(new ProcessToolRunner()).Run("exit 3", TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal((ReviewActionEnd.Exited, 3), (run.End, run.ExitCode));
    }

    [Fact]
    public async Task A_script_that_leaves_a_background_child_ends_with_the_script_and_keeps_stderr()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var run = await new ShellReviewActionRunner(new ProcessToolRunner()).Run("sleep 30 & echo out; echo oops >&2; exit 2", TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
        Assert.Equal((ReviewActionEnd.Exited, 2), (run.End, run.ExitCode));
        Assert.Contains("out", run.Output, StringComparison.Ordinal);
        Assert.Contains("oops", run.Output, StringComparison.Ordinal);
    }
}
