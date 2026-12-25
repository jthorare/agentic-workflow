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
        AddWorkflowTask(e, now);
        AddActivity(e, now);
    }

    private void AddWorkflowTask(HistoryEvent e, DateTimeOffset now)
    {
        if (e.EventType == EventType.WorkflowTaskScheduled)
        {
            WorkflowTasks++;
        }
        else if (e.EventType == EventType.WorkflowTaskStarted)
        {
            TaskWait += Since(e.WorkflowTaskStartedEventAttributes?.ScheduledEventId, now);
        }
        else if (e.EventType == EventType.WorkflowTaskCompleted)
        {
            TaskRun += Since(e.WorkflowTaskCompletedEventAttributes?.StartedEventId, now);
        }
    }

    private void AddActivity(HistoryEvent e, DateTimeOffset now)
    {
        if (e.EventType == EventType.ActivityTaskScheduled)
        {
            Activities++;
        }
        else if (e.EventType == EventType.ActivityTaskStarted)
        {
            ActivityWait += Since(e.ActivityTaskStartedEventAttributes?.ScheduledEventId, now);
        }
        else if (e.EventType == EventType.ActivityTaskCompleted)
        {
            ActivityRun += Since(e.ActivityTaskCompletedEventAttributes?.StartedEventId, now);
        }
    }

    // why: an event can name one that this history does not hold (a page that was cut); that adds no time instead of failing the check that reads it
    private TimeSpan Since(long? id, DateTimeOffset now) => id is { } known && _at.TryGetValue(known, out var then) ? now - then : TimeSpan.Zero;
}
