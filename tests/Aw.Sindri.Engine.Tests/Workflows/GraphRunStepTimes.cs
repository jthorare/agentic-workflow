using System.Globalization;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.History.V1;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// Where the time of one run went, read from its Temporal history (#6367): how long its workflow tasks and its activities waited for a worker, and how long they ran.
/// The two counts don't change with the load of the computer; the times do. Local activities run inside a workflow task and count as its run time.
/// </summary>
internal sealed class GraphRunStepTimes
{
    private readonly Dictionary<long, DateTimeOffset> _at = [];
    private DateTimeOffset? _first;
    private DateTimeOffset _last;

    public int WorkflowTasks { get; private set; }

    public int Activities { get; private set; }

    public TimeSpan TaskWait { get; private set; }

    public TimeSpan TaskRun { get; private set; }

    public TimeSpan ActivityWait { get; private set; }

    public TimeSpan ActivityRun { get; private set; }

    public TimeSpan Whole => _first is { } first ? _last - first : TimeSpan.Zero;

    public static GraphRunStepTimes Of(IEnumerable<HistoryEvent> events)
    {
        var times = new GraphRunStepTimes();
        foreach (var e in events)
        {
            times.Add(e, e.EventTime.ToDateTimeOffset());
        }

        return times;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Whole.TotalMilliseconds:F0} ms in the history; workflow tasks: {WorkflowTasks}, waited {TaskWait.TotalMilliseconds:F0} ms, ran {TaskRun.TotalMilliseconds:F0} ms; activities: {Activities}, waited {ActivityWait.TotalMilliseconds:F0} ms, ran {ActivityRun.TotalMilliseconds:F0} ms");

    private void Add(HistoryEvent e, DateTimeOffset now)
    {
        _at[e.EventId] = now;
        _first ??= now;
        _last = now;
        switch (e.EventType)
        {
            case EventType.WorkflowTaskScheduled:
                WorkflowTasks++;
                break;
            case EventType.WorkflowTaskStarted:
                TaskWait += Since(e.WorkflowTaskStartedEventAttributes?.ScheduledEventId, now);
                break;
            case EventType.WorkflowTaskCompleted:
                TaskRun += Since(e.WorkflowTaskCompletedEventAttributes?.StartedEventId, now);
                break;
            case EventType.ActivityTaskScheduled:
                Activities++;
                break;
            case EventType.ActivityTaskStarted:
                ActivityWait += Since(e.ActivityTaskStartedEventAttributes?.ScheduledEventId, now);
                break;
            case EventType.ActivityTaskCompleted:
                ActivityRun += Since(e.ActivityTaskCompletedEventAttributes?.StartedEventId, now);
                break;
            default:
                break;
        }
    }

    // why: an event can name one that this history does not hold (a page that was cut); that adds no time instead of failing the check that reads it
    private TimeSpan Since(long? id, DateTimeOffset now) => id is { } known && _at.TryGetValue(known, out var then) ? now - then : TimeSpan.Zero;
}
