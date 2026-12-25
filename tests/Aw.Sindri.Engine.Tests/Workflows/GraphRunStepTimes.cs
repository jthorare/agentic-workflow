using System.Globalization;
using Temporalio.Api.History.V1;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// Where the time of one run went, read from its Temporal history (#6367): how long its workflow tasks and its activities waited for a worker, and how long they ran.
/// The two counts don't change with the load of the computer; the times do. Local activities run inside a workflow task and count as its run time.
/// </summary>
internal sealed class GraphRunStepTimes
{
    public int WorkflowTasks { get; }

    public int Activities { get; }

    public TimeSpan TaskWait { get; }

    public TimeSpan TaskRun { get; }

    public TimeSpan ActivityWait { get; }

    public TimeSpan ActivityRun { get; }

    public TimeSpan Whole { get; }

    public static GraphRunStepTimes Of(IEnumerable<HistoryEvent> events) => throw new NotSupportedException();

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Whole.TotalMilliseconds:F0} ms in the history; workflow tasks: {WorkflowTasks}, waited {TaskWait.TotalMilliseconds:F0} ms, ran {TaskRun.TotalMilliseconds:F0} ms; activities: {Activities}, waited {ActivityWait.TotalMilliseconds:F0} ms, ran {ActivityRun.TotalMilliseconds:F0} ms");
}
