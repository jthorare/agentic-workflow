using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>The static helpers of <see cref="GraphAgentLoop"/>: how a session's end reads, the watch and the hold activity.</summary>
internal sealed partial class GraphAgentLoop
{
    // The failure of a session that ended with no report and no outputs: how it ended, then what recovery found, then what the sandbox refused (#3565).
    private static string NoReport(AgentSessionState state, AgentNodeRecovered recovered)
    {
        var why = state.EndedAs switch
        {
            AgentSessionEnd.Lost => "lost: the session stopped heartbeating",
            AgentSessionEnd.Interrupted => "interrupted: Sindri stopped while the session was working",
            AgentSessionEnd.Idle or AgentSessionEnd.Stalled => "idle: the agent sat idle at its prompt with no report",
            AgentSessionEnd.QuotaUnknown => Core.SindriErrors.QuotaUnknown.Code,
            AgentSessionEnd.UsageLimit => "usage limit: the agent stopped on its usage limit with no report",
            AgentSessionEnd.SwitchRequested => "switch: the session was closed for a switch with no report",
            AgentSessionEnd.Exit or AgentSessionEnd.Limit or null or _ => $"exit: the agent exited (code {state.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}) without reporting",
        };
        var text = recovered.Reason is { } detail ? $"{why}; {detail}" : why;
        return recovered.Denials is { } refused ? $"{text}; {refused}" : text;
    }

    // The node's raw text of a failed session: the heading marks what follows as the agent's own words.
    private static string? TerminalText(string? terminal) => terminal is null ? null : AgentTerminalText.Heading + "\n" + terminal;

    // Why a session that ended can't have finished the node: a report the engine refused it for, or a sandbox limit. Null when its output folder may still prove it did.
    private static string? Unrecoverable(AgentSessionState state) =>
        state.EndedAs == AgentSessionEnd.QuotaUnknown ? $"{Core.SindriErrors.QuotaUnknown.Code}: quota could not be verified, so no other agent was started"
        : state.Refused ? $"exit: {state.Detail}"
        : state.EndedAs == AgentSessionEnd.Limit ? $"limit: the sandbox killed the session ({state.Limit?.Detail})"
        : null;

    internal static AgentNodeEnding TimedOut(TimeSpan timeout, (TimeSpan Added, TimeSpan Waited) slot = default) =>
        new(Outputs: null, slot.Waited > TimeSpan.Zero
            ? string.Create(CultureInfo.InvariantCulture, $"timeout: the node ran past its limit of {timeout.TotalSeconds:0} s: {Math.Max(0, (timeout + slot.Added - slot.Waited).TotalSeconds):0} s worked and {slot.Waited.TotalSeconds:0} s waited for a build slot (time a person held it does not count)")
            : string.Create(CultureInfo.InvariantCulture, $"timeout: the node ran past its limit of {timeout.TotalSeconds:0} s (time a person held it does not count)"));

    // At the end of the time limit: what the step's jobs waited for a build slot is given back, at most the limit again, then the time Sindri was stopped, and the deadline moves.
    private static async Task<TimeSpan> ForSlotWait(AgentWait wait, TimeSpan timeout, Session session)
    {
        var extra = await SlotExtra(wait, timeout, session).ConfigureAwait(true) + await DownExtra(wait).ConfigureAwait(true);
        if (extra > TimeSpan.Zero)
        {
            await session.Events.MoveDeadline(new DateTimeOffset(Workflow.UtcNow) + extra).ConfigureAwait(true);
        }

        return extra;
    }

    private static async Task<TimeSpan> SlotExtra(AgentWait wait, TimeSpan timeout, Session session)
    {
        // @removeAfter 2027-03-31: The archived agent timeout predates the slot wait.
        if (wait.Since is not { } since || session.Launched.Worktree is not { } worktree || !Workflow.Patched("graph-slot-wait-1"))
        {
            return TimeSpan.Zero;
        }

        var waited = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.SlotWaitedAsync(new AgentSlotWait(worktree, since, new DateTimeOffset(Workflow.UtcNow))), _agentRead).ConfigureAwait(true);
        var extra = SlotWaits.Extra(waited, timeout, wait.SlotWait.Added);
        wait.SlotWait = (wait.SlotWait.Added + extra, waited);
        return extra;
    }

    // The agent's session goes on while Sindri is stopped (issue 6025), and the node's clock ran through the gap: the node gets all of it back, each stop once.
    private static async Task<TimeSpan> DownExtra(AgentWait wait)
    {
        // @removeAfter 2027-03-31: Older waits omit the downtime check.
        if (wait.Since is not { } since || !Workflow.Patched("graph-down-gap-1"))
        {
            return TimeSpan.Zero;
        }

        var down = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.DownAsync(new AgentDownAsk(since, new DateTimeOffset(Workflow.UtcNow))), _agentRead).ConfigureAwait(true);
        var extra = down - wait.DownAdded;
        if (extra <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        wait.DownAdded = down;
        return extra;
    }

    // The watch ends by its own cancel or by the session's end; either way its outcome was read already or is not wanted, so a cancelled or failed watch is not an error here.
    private static async Task Observe(Task watch)
    {
        try
        {
            await watch.ConfigureAwait(true);
        }
        catch (Exception e) when (TemporalException.IsCanceledException(e) || e is ActivityFailureException)
        {
            // the cancel above, or a failure Ended already turned into the node's error
        }
    }

    private static Task Hold(AgentWait wait, bool held) =>
        Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.HoldAsync(new AgentNodeHeld(wait.Launch, held)), _agentRead);

    private static ActivityOptions WatchOptions(CancellationToken stop) => new()
    {
        StartToCloseTimeout = TimeSpan.FromDays(30),
        HeartbeatTimeout = TimeSpan.FromMinutes(1),
        RetryPolicy = GraphActivityOptions.Unbounded,
        CancellationToken = stop,
        CancellationType = ActivityCancellationType.TryCancel,
    };

    // why: the agent's failure output goes through Fit like a succeeded one, so one over 64 KB stays parseable JSON with 'Truncated' set (#3419)
    // The input is fitted too (#3486): it is the interpolated config, and a big prompt must not reach the store as cut, unparseable text. A cut input never sets 'Truncated' (#3896).
    private static GraphBlockOutcome Failed(string? input, string error, string? output = null)
    {
        var fitted = StoredJson.Fit(output);
        var fitInput = StoredJson.Fit(input);
        return new(NodeRunStatus.Failed, fitInput.Text, fitted.Text, [], error, Truncated: fitted.Cut);
    }

    // What a failed node keeps of the agent's work: the last refused report and the declared output files it wrote. Null when both are empty, so a node that left nothing keeps no output.
    private static string? FailureOutputOf(string? refusedReport, string? files)
    {
        var output = new JsonObject();
        if (!string.IsNullOrEmpty(refusedReport))
        {
            output["lastRefusedReport"] = refusedReport;
        }

        if (files is not null && JsonNode.Parse(files) is JsonObject { Count: > 0 } parsed)
        {
            output["files"] = parsed;
        }

        return output.Count == 0 ? null : output.ToJsonString();
    }

    // The ask activity reads the state file this often and hands back after the cap with nothing new (#3151). Each call is one activity in the run's history, so the cap keeps a long node to a few calls.
    private static readonly TimeSpan _defaultAskEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _defaultAskCap = TimeSpan.FromMinutes(10);

    // After a round of the wait: records an ask that finished, then tells the idle sweep about a takeover or a handback. A handback moves the deadline by the time the node was held.
    private static async Task Settle(AgentWait wait, bool held, TimeSpan remaining, Session session)
    {
        if (session.Poll is { Done: true } finished)
        {
            await finished.Complete().ConfigureAwait(true);
        }

        if (wait.TakenOver == held)
        {
            return;
        }

        await Hold(wait, wait.TakenOver).ConfigureAwait(true);   // the idle sweep is told, and the next round runs the clock or stops it
        if (held)
        {
            await session.Events.MoveDeadline(new DateTimeOffset(Workflow.UtcNow) + remaining).ConfigureAwait(true);   // why: the clock stood still while a person held the node, so the deadline moves by that time
        }
    }

    private sealed record Session(AgentNodeRef Reference, AgentLaunched Launched, NodeAgentRecorder Events, AgentAskPoll? Poll);
}
