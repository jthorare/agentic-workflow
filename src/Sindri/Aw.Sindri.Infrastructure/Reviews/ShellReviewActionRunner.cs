using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Reviews;

/// <summary><see cref="IReviewActionRunner"/> with <c language="text">sh -c</c> (#5525 R3): the script is one argument, never joined to other text.</summary>
/// <param name="runner">Runs the shell.</param>
internal sealed class ShellReviewActionRunner(IToolRunner runner) : IReviewActionRunner
{
    private const int OutputTail = 8000;

    public ValueTask<ReviewActionRun> Run(string script, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        var run = runner.Run("sh", ["-c", script], timeout, new ToolRunOptions(StandardOutputTail: OutputTail), cancellationToken);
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
