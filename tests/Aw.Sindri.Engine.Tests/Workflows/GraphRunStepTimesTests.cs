using Aw.Kernel.Testing;
using Google.Protobuf.WellKnownTypes;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.History.V1;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The reader that tells the latency check where a run's time went (#6367), on a history written by hand.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphRunStepTimesTests
{
    private static readonly DateTimeOffset _start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_history_is_split_into_the_waits_and_the_runs_of_its_tasks()
    {
        var times = GraphRunStepTimes.Of(OneActivityBetweenTwoWorkflowTasks());

        Assert.Equal(2, times.WorkflowTasks);
        Assert.Equal(1, times.Activities);
        Assert.Equal(TimeSpan.FromMilliseconds(15), times.TaskWait);
        Assert.Equal(TimeSpan.FromMilliseconds(40), times.TaskRun);
        Assert.Equal(TimeSpan.FromMilliseconds(5), times.ActivityWait);
        Assert.Equal(TimeSpan.FromMilliseconds(100), times.ActivityRun);
        Assert.Equal(TimeSpan.FromMilliseconds(160), times.Whole);
    }

    [Fact]
    public void Its_text_names_every_number_once()
    {
        var times = GraphRunStepTimes.Of(OneActivityBetweenTwoWorkflowTasks());

        Assert.Equal("160 ms in the history; workflow tasks: 2, waited 15 ms, ran 40 ms; activities: 1, waited 5 ms, ran 100 ms", times.ToString());
    }

    [Fact]
    public void An_event_that_names_one_the_history_does_not_hold_adds_no_time()
    {
        var times = GraphRunStepTimes.Of([At(7, EventType.ActivityTaskStarted, 50, static e => e.ActivityTaskStartedEventAttributes = new ActivityTaskStartedEventAttributes { ScheduledEventId = 5 })]);

        Assert.Equal(TimeSpan.Zero, times.ActivityWait);
        Assert.Equal(TimeSpan.Zero, times.Whole);
    }

    private static HistoryEvent[] OneActivityBetweenTwoWorkflowTasks() =>
    [
        At(1, EventType.WorkflowExecutionStarted, 0),
        At(2, EventType.WorkflowTaskScheduled, 0),
        At(3, EventType.WorkflowTaskStarted, 10, static e => e.WorkflowTaskStartedEventAttributes = new WorkflowTaskStartedEventAttributes { ScheduledEventId = 2 }),
        At(4, EventType.WorkflowTaskCompleted, 40, static e => e.WorkflowTaskCompletedEventAttributes = new WorkflowTaskCompletedEventAttributes { ScheduledEventId = 2, StartedEventId = 3 }),
        At(5, EventType.ActivityTaskScheduled, 40),
        At(6, EventType.ActivityTaskStarted, 45, static e => e.ActivityTaskStartedEventAttributes = new ActivityTaskStartedEventAttributes { ScheduledEventId = 5 }),
        At(7, EventType.ActivityTaskCompleted, 145, static e => e.ActivityTaskCompletedEventAttributes = new ActivityTaskCompletedEventAttributes { ScheduledEventId = 5, StartedEventId = 6 }),
        At(8, EventType.WorkflowTaskScheduled, 145),
        At(9, EventType.WorkflowTaskStarted, 150, static e => e.WorkflowTaskStartedEventAttributes = new WorkflowTaskStartedEventAttributes { ScheduledEventId = 8 }),
        At(10, EventType.WorkflowTaskCompleted, 160, static e => e.WorkflowTaskCompletedEventAttributes = new WorkflowTaskCompletedEventAttributes { ScheduledEventId = 8, StartedEventId = 9 }),
        At(11, EventType.WorkflowExecutionCompleted, 160),
    ];

    private static HistoryEvent At(long id, EventType type, int milliseconds, Action<HistoryEvent>? attributes = null)
    {
        var e = new HistoryEvent { EventId = id, EventType = type, EventTime = Timestamp.FromDateTimeOffset(_start.AddMilliseconds(milliseconds)) };
        attributes?.Invoke(e);
        return e;
    }
}
