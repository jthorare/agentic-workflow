using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Reviews;

/// <summary><see cref="IReviewActionRunner"/> with <c language="text">sh -c</c> (#5525 R3): the script is one argument, never joined to other text.</summary>
/// <param name="runner">Runs the shell.</param>
internal sealed class ShellReviewActionRunner(IToolRunner runner) : IReviewActionRunner
{
    private const int OutputTail = 8000;
    private const string Wrapper = "f=$(mktemp) || exit 1; sh -c \"$1\" sh >\"$f\" 2>&1 </dev/null; c=$?; tail -c 8000 \"$f\"; rm -f \"$f\"; exit $c";

    public ValueTask<ReviewActionRun> Run(string script, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        // The script's output goes to a file, so a background child it leaves behind holds the file, not the pipe this call reads: the call ends when the script does. Both streams are kept.
        var run = runner.Run("sh", ["-c", Wrapper, "sh", script], timeout, new ToolRunOptions(StandardOutputTail: OutputTail), cancellationToken);
        var end = run.Outcome switch
        {
            ToolOutcome.Exited => ReviewActionEnd.Exited,
            ToolOutcome.TimedOut => ReviewActionEnd.TimedOut,
            ToolOutcome.Cancelled => ReviewActionEnd.Cancelled,
            ToolOutcome.Missing => ReviewActionEnd.Missing,
            _ => ReviewActionEnd.Missing,
        };
        return ValueTask.FromResult(new ReviewActionRun(end, run.ExitCode, run.Output));
    }
}
