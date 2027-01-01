using System.Text.Json.Nodes;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>The wait of <see cref="GraphAgentLoop"/> on a 'run_skill' node's result, and how the node leaves with it.</summary>
internal sealed partial class GraphAgentLoop
{
    private static GraphBlockOutcome Leave(SkillNodeLaunched started, (AgentNodeEnding Ending, string? Outcome) ended, PublicationEnd published, AgentNodeClosed closed, NodeRunAddress address)
    {
        var (ending, outcome) = ended;
        var input = started.Started.Input;
        if (published.Failure is { } unpublished)
        {
            return Failed(input, unpublished, Succeeded(input, ending.Outputs, started.Started.Branch ?? address.WorkBranch, closed).Output) with { Tokens = closed.Tokens };
        }

        var left = published.Branch ?? outcome;
        var kept = started.Watch?.Block.Pushes ?? false ? KeptBranch(ending, left, started.Started.Branch ?? address.WorkBranch) : ending;
        var done = FinishSkill(input, kept, left, started.Started.Branch ?? address.WorkBranch, closed);
        return published.Branch is { } only ? done with { Taken = [only] } : done;
    }

    internal static GraphBlockOutcome FinishSkill(string? input, AgentNodeEnding ending, string? outcome, string branch, AgentNodeClosed closed)
    {
        if (ending.Failure is not null || outcome is null)
        {
            return Failed(input, ending.Failure ?? NoOutcome, ending.FailureOutput) with { Tokens = closed.Tokens, Raw = TerminalText(ending.Terminal) };
        }

        if (closed.Unpublished && string.Equals(outcome, SkillReport.NoCodeOutcome, StringComparison.Ordinal))
        {
            var unpublished = $"waiting: ready to publish, not finished: the step reported done but branch {branch} holds uncommitted or unpushed changes";
            return Failed(input, unpublished, ending.Outputs) with { Tokens = closed.Tokens };
        }

        var succeeded = Succeeded(input, ending.Outputs, branch, closed);
        return SkillOutcome(succeeded, outcome, ending.Outputs) with { Tokens = closed.Tokens };
    }

    private const string NoOutcome = "the skill ended with no outcome";

    // A block that pushes says where its commits are when it fails.
    private static AgentNodeEnding KeptBranch(AgentNodeEnding ending, string? outcome, string branch) =>
        ending.Failure is null && outcome is not null
            ? ending
            : ending with { Failure = $"{ending.Failure ?? NoOutcome}; any commits stay on local branch {branch}, and if git rejected a push its reason is in the session's output" };

    // The outputs gain the outcome, and the node leaves by 'out' and by the outcome, so an edge on 'pass' runs only when the skill said pass. A block output wins over a standard field of its name.
    private static GraphBlockOutcome SkillOutcome(GraphBlockOutcome succeeded, string outcome, string? declared)
    {
        var output = succeeded.Output is { } text && JsonNode.Parse(text) is JsonObject parsed ? parsed : [];
        foreach (var (name, value) in declared is not null && JsonNode.Parse(declared) is JsonObject outputs ? outputs : [])
        {
            output[name] = value?.DeepClone();
        }

        output["outcome"] = outcome;
        var fitted = StoredJson.Fit(output.ToJsonString());
        return succeeded with { Output = fitted.Text, Truncated = fitted.Cut, Taken = TakenBy(outcome) };
    }

    // why: a done-without-code step leaves by no handle, so nothing after it (review, merge, a tracker move) runs
    private static IReadOnlyList<string> TakenBy(string outcome) => outcome switch
    {
        SkillReport.NoCodeOutcome => [],
        "out" => ["out"],
        _ => ["out", outcome],
    };

    // Waits for the result, the session's end or the timeout, whichever comes first; a takeover stops the clock and a handback starts it again with what was left, as for a 'run_agent' node.
    private static async Task<(AgentNodeEnding Ending, string? Outcome)> WaitForSkill(AgentWait wait, Task<SkillNodeEnded> watch, TimeSpan timeout, Session session)
    {
        var remaining = timeout;
        while (true)
        {
            var held = wait.TakenOver;
            if (!held && remaining <= TimeSpan.Zero)
            {
                remaining = await ForSlotWait(wait, timeout, session).ConfigureAwait(true);
                if (remaining <= TimeSpan.Zero)
                {
                    return (TimedOut(timeout, wait.SlotWait), null);
                }
            }

            await Sync(session, wait, held).ConfigureAwait(true);
            var began = Workflow.UtcNow;
            var met = await Round(wait, watch, held, remaining, () => session.Poll?.Done == true).ConfigureAwait(true);
            if (!held)
            {
                remaining -= Workflow.UtcNow - began;
            }

            if (watch.IsCompleted)
            {
                var (ended, outcome) = await SkillEnded(watch, session.Reference).ConfigureAwait(true);
                return (ended.Continuable ? ended with { Left = remaining } : ended, outcome);
            }

            if (!met)
            {
                remaining = TimeSpan.Zero;   // the top of the loop ends the node, or gives a wait for a build slot back
                continue;
            }

            await Settle(wait, held, remaining, session).ConfigureAwait(true);
        }
    }

    internal static async Task<(AgentNodeEnding Ending, string? Outcome)> SkillEnded(Task<SkillNodeEnded> watch, AgentNodeRef reference)
    {
        SkillNodeEnded ended;
        try
        {
            ended = await watch.ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return (new AgentNodeEnding(Outputs: null, $"lost: the watch of the session failed: {e.InnerException?.Message ?? e.Message}"), null);
        }

        if (ended.Failure is { } failure)
        {
            return (new AgentNodeEnding(Outputs: null, "exit: " + failure), null);
        }

        if (ended.Outcome is { } outcome)
        {
            return (new AgentNodeEnding(ended.Outputs ?? "{}", Failure: null), outcome);
        }

        if (ended.Session.EndedAs is AgentSessionEnd.UsageLimit or AgentSessionEnd.SwitchRequested)
        {
            return (new AgentNodeEnding(Outputs: null, NoResult(ended.Session), Continuable: true) { Terminal = ended.Session.Terminal }, null);
        }

        var ending = LostEnding(ended, reference) ?? new AgentNodeEnding(Outputs: null, Unfinished(ended));
        return (ending with { Terminal = ended.Session.Terminal }, null);
    }

    // How a lost or interrupted session with something left to say reads, or null.
    private static AgentNodeEnding? LostEnding(SkillNodeEnded ended, AgentNodeRef reference)
    {
        if (ended.LostDetail is not { } detail || Unrecoverable(ended.Session) is not null)
        {
            return null;
        }

        var address = NodeRunAddress.Of(reference.Run, reference.Node, reference.ItemIndex);
        var what = ended.Session.EndedAs == AgentSessionEnd.Interrupted
            ? $"interrupted: Sindri stopped while {address.Launch().Value} was working. Nothing was run again. Its work is kept on {address.WorkBranch}; check it there before a rerun, which starts the step over."
            : $"lost: {address.Launch().Value} stopped heartbeating. Inspect {address.WorkBranch} before retrying.";
        return new AgentNodeEnding(Outputs: null, $"{what} {detail}");
    }

    private static string Unfinished(SkillNodeEnded ended) =>
        Unrecoverable(ended.Session) ?? (ended.Question is { } question ? "waiting: " + question : NoResult(ended.Session));

    private static string NoResult(AgentSessionState state) => state.EndedAs switch
    {
        AgentSessionEnd.Lost => "lost: the session stopped heartbeating before the skill wrote a finished result",
        AgentSessionEnd.Interrupted => "interrupted: Sindri stopped before the skill wrote a finished result",
        AgentSessionEnd.Idle or AgentSessionEnd.Stalled => "idle: the agent sat idle at its prompt with no finished result",
        AgentSessionEnd.QuotaUnknown => Core.SindriErrors.QuotaUnknown.Code,
        AgentSessionEnd.UsageLimit => "usage limit: the agent stopped on its usage limit before the skill wrote a finished result",
        AgentSessionEnd.SwitchRequested => "switch: the session was closed for a switch before the skill wrote a finished result",
        AgentSessionEnd.Exit or AgentSessionEnd.Limit or null or _ => "exit: the agent exited without a finished result in its result file",
    };
}
