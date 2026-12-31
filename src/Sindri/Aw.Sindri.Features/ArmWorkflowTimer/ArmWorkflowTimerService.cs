using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ArmWorkflowTimer;

/// <summary>Stores a timer and starts its workflow. Any agent session or the owner may arm one; the node is the caller's own launch unless named.</summary>
internal sealed class ArmWorkflowTimerService(IWorkflowRunStore runs, IWorkflowStore workflows, IWorkflowTimers timers, IAgentTimerControl control, TimeProvider clock)
    : IService<ArmWorkflowTimerRequest, ArmWorkflowTimerResponse>
{
    private const string AgentType = "run_agent";
    private const int MaxNote = 500;
    private const int MaxKey = 200;

    // why: a for_each's item positions are searched when only the launch id names the caller
    private const int MaxItems = 500;

    public async ValueTask<Result<ArmWorkflowTimerResponse>> Handle(ArmWorkflowTimerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Note is not { Length: > 0 and <= MaxNote } || request.Key is not { Length: > 0 and <= MaxKey })
        {
            return SindriErrors.InvalidInput.With($"a timer needs a note of 1 to {MaxNote} characters and a key of 1 to {MaxKey}");
        }

        var fireAt = FireAt(request);
        if (fireAt.IsError)
        {
            return fireAt.Error;
        }

        var run = await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        if (run.Value.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
        {
            return SindriErrors.GraphRunEnded.With($"the run '{request.Run.Value}' already ended; there is nothing to wake");
        }

        var revision = await workflows.GetRevision(run.Value.WorkflowId, run.Value.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var armed = await timers.OfRun(request.Run, cancellationToken).ConfigureAwait(false);
        if (armed.IsError)
        {
            return armed.Error;
        }

        var address = Address(request, revision.Value.Spec, armed.Value);
        return address.IsError ? address.Error : await Arm(request, address.Value, fireAt.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ArmWorkflowTimerResponse>> Arm(ArmWorkflowTimerRequest request, NodeRunAddress address, DateTimeOffset fireAt, CancellationToken cancellationToken)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{address.Run.Value}|{address.Node.Value}|{address.ItemIndex}|{request.Key}");
        var stored = await timers.Add(
            new WorkflowTimer
            {
                Id = WorkflowTimerId.From("tmr_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..20]),
                Run = address.Run,
                Node = address.Node,
                ItemIndex = address.ItemIndex,
                Key = request.Key,
                Note = request.Note,   // the store scrubs it
                FireAt = fireAt,
                State = WorkflowTimer.Armed,
                Launch = request.Caller ?? address.Launch(),
                ArmedBy = request.By,
            },
            cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        var timer = stored.Value;
        if (string.Equals(timer.State, WorkflowTimer.Armed, StringComparison.Ordinal))
        {
            var started = await control.Start(timer, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;   // the same key arms it again
            }
        }

        return new ArmWorkflowTimerResponse(timer.Id.Value, timer.Node.Value, timer.ItemIndex, timer.FireAt, timer.State);
    }

    private Result<DateTimeOffset> FireAt(ArmWorkflowTimerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Delay) == string.IsNullOrWhiteSpace(request.At))
        {
            return SindriErrors.InvalidInput.With("give exactly one of 'delay' (such as +30m) and 'at' (such as 2026-12-20T09:00:00Z)");
        }

        if (request.Delay is { Length: > 0 } delay)
        {
            var parsed = BlockDuration.Parse(delay.Trim().TrimStart('+'));
            return parsed.IsError ? parsed.Error : clock.GetUtcNow() + parsed.Value;
        }

        var at = request.At!.Trim();   // why: exactly one of delay and at is given, and delay was not
        var zoned = at.EndsWith('Z') || (at.Length > 6 && at[^6] is '+' or '-' && at[^3] == ':');
        if (!zoned || !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
        {
            return SindriErrors.InvalidInput.With($"'{at}' is not a time with a zone; write one such as 2026-12-20T09:00:00Z");
        }

        return time > clock.GetUtcNow() ? time : SindriErrors.InvalidInput.With($"the time {at} has passed; write a later 'at'");
    }

    // The named node, or the one whose launch (or follow-up launch) is calling.
    private static Result<NodeRunAddress> Address(ArmWorkflowTimerRequest request, GraphSpec spec, IReadOnlyList<WorkflowTimer> armed)
    {
        var agents = spec.Nodes.Where(static n => string.Equals(n.Type, AgentType, StringComparison.Ordinal)).Select(static n => n.Id).ToList();
        if (request.Node is { Length: > 0 } named)
        {
            return Named(request, agents, named);
        }

        return request.Caller is { } caller && Calling(request.Run, agents, armed, caller) is { } found
            ? found
            : SindriErrors.InvalidInput.With("this call is not a session of an agent node of the run; name the node");
    }

    private static Result<NodeRunAddress> Named(ArmWorkflowTimerRequest request, List<NodeId> agents, string named) =>
        NodeId.TryFrom(named, out var id) && agents.Contains(id) && (request.Item ?? 0) >= 0
            ? NodeRunAddress.Of(request.Run, id, request.Item ?? 0)
            : SindriErrors.InvalidInput.With($"'{named}' is not a run_agent node of this run's workflow (only an agent's node takes a timer)");

    private static NodeRunAddress? Calling(WorkflowRunId run, List<NodeId> agents, IReadOnlyList<WorkflowTimer> armed, LaunchId caller)
    {
        foreach (var node in agents)
        {
            for (var item = 0; item <= MaxItems; item++)
            {
                var address = NodeRunAddress.Of(run, node, item);
                if (address.Launch() == caller || address.PivotLaunch() == caller || armed.Any(t => t.Node == node && t.ItemIndex == item && address.FollowUp(t.Id) == caller))
                {
                    return address;
                }
            }
        }

        return null;
    }
}
