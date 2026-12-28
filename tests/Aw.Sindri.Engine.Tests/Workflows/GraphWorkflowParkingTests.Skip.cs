using System.Globalization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.History.V1;
using Temporalio.Exceptions;

namespace Aw.Sindri.Tests.Workflows;

public sealed partial class GraphWorkflowParkingTests
{
    // why: longer than the 'Answer' update's own short timer, so what counts is the timer the node is parked on
    private static readonly TimeSpan _parkedTimer = TimeSpan.FromSeconds(6);

    private static Task SkipUntilEnded(GraphRig rig, WorkflowRunId run, TimeSpan step, params string[] children) =>
        Skip(rig, [run.Value, .. children], step, async () =>
            (await rig.Runs.Get(run, Token)).Value.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled);

    private static Task SkipUntilRunning(GraphRig rig, WorkflowRunId run, string node, TimeSpan step) =>
        Skip(rig, [run.Value], step, async () => (await rig.NodeStatuses(run)).TryGetValue(node, out var status) && status == NodeRunStatus.Running);

    // why: the server did not skip time on its own while GetResultAsync waited (both timer tests hung), so the test skips it; only while a parked timer is open, because the server holds its
    // clock while a task is in flight and the skip call then waits for that task in real time (issue 5660). A skip that still does not end names the tasks in the history
    private static async Task Skip(GraphRig rig, IReadOnlyList<string> workflows, TimeSpan step, Func<Task<bool>> done)
    {
        using var limit = Limit();
        try
        {
            while (!await done())
            {
                if (await HasOpenTimer(rig, workflows))
                {
                    await rig.Environment.DelayAsync(step);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
            }
        }
        catch (Exception e) when (e is RpcException or OperationCanceledException && !Token.IsCancellationRequested)
        {
            throw new InvalidOperationException($"the clock skip did not end: {e.Message}\n{await Histories(rig, workflows)}", e);
        }
    }

    private static async Task<bool> HasOpenTimer(GraphRig rig, IReadOnlyList<string> workflows)
    {
        foreach (var workflow in workflows)
        {
            var events = await History(rig, workflow);
            var closed = events.Select(static e => e.TimerFiredEventAttributes?.StartedEventId ?? e.TimerCanceledEventAttributes?.StartedEventId ?? 0).ToHashSet();
            if (events.Any(e => e.TimerStartedEventAttributes is { } timer && timer.StartToFireTimeout.ToTimeSpan() >= _parkedTimer && !closed.Contains(e.EventId)))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<IReadOnlyList<HistoryEvent>> History(GraphRig rig, string workflowId)
    {
        try
        {
            return [.. (await rig.Client.GetWorkflowHandle(workflowId).FetchHistoryAsync()).Events];
        }
        catch (RpcException e) when (e.Code == RpcException.StatusCode.NotFound)   // boundary: a child workflow that has not started yet
        {
            return [];
        }
    }

    // why: a task that is scheduled or started here with no completion after it is the one that was in flight
    private static async Task<string> Histories(GraphRig rig, IReadOnlyList<string> workflows)
    {
        var lines = new List<string>();
        foreach (var workflow in workflows)
        {
            lines.Add($"history of {workflow}:");
            try
            {
                lines.AddRange((await History(rig, workflow)).Select(static e => string.Create(CultureInfo.InvariantCulture,
                    $"  {e.EventId} {e.EventTime.ToDateTime():HH:mm:ss.fff} {e.EventType}{(e.EventType == EventType.ActivityTaskScheduled ? " " + e.ActivityTaskScheduledEventAttributes.ActivityType.Name : string.Empty)}")));
            }
            catch (RpcException e)
            {
                lines.Add("  could not be read: " + e.Message);
            }
        }

        return string.Join('\n', lines);
    }
}
