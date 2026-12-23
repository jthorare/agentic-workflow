using System.Text.Json.Nodes;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

// What a skill session's result makes of the node.
internal sealed partial class GraphAgentLoop
{
    internal static GraphBlockOutcome FinishSkill(SkillFinish finish)
    {
        var (input, ending, outcome, address, closed) = finish;
        var (pushes, branch) = (finish.Pushes, finish.Branch);
        if (ending.Failure is not null || outcome is null)
        {
            var failure = ending.Failure ?? "the skill ended with no outcome";
            if (pushes)
            {
                failure += $"; any commits stay on local branch {branch ?? address.WorkBranch}, and if git rejected a push its reason is in the session's output";
            }

            return Failed(input, failure, ending.FailureOutput) with { Tokens = closed.Tokens };
        }

        if (closed.Unpublished && string.Equals(outcome, SkillReport.NoCodeOutcome, StringComparison.Ordinal))
        {
            var unpublished = $"waiting: ready to publish, not finished: the step reported done but branch {branch ?? address.WorkBranch} holds uncommitted or unpushed changes";
            return Failed(input, unpublished, ending.Outputs) with { Tokens = closed.Tokens };
        }

        var succeeded = Succeeded(input, ending.Outputs, branch ?? address.WorkBranch, closed);
        return SkillOutcome(succeeded, outcome, ending.Outputs) with { Tokens = closed.Tokens };
    }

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
            return (new AgentNodeEnding(Outputs: null, NoResult(ended.Session), Continuable: true), null);
        }

        return (new AgentNodeEnding(Outputs: null, WhyNoResult(ended, reference)), null);
    }

    private static string WhyNoResult(SkillNodeEnded ended, AgentNodeRef reference)
    {
        if (ended.LostDetail is { } detail && Unrecoverable(ended.Session) is null)
        {
            var address = NodeRunAddress.Of(reference.Run, reference.Node, reference.ItemIndex);
            var what = ended.Session.EndedAs == AgentSessionEnd.Interrupted
                ? $"interrupted: Sindri stopped while {address.Launch().Value} was working. Nothing was run again. Its work is kept on {address.WorkBranch}; check it there before a rerun, which starts the step over."
                : $"lost: {address.Launch().Value} stopped heartbeating. Inspect {address.WorkBranch} before retrying.";
            return $"{what} {detail}";
        }

        return Unrecoverable(ended.Session) ?? (ended.Question is { } question ? "waiting: " + question : NoResult(ended.Session));
    }

    private static string NoResult(AgentSessionState state) => state.EndedAs switch
    {
        AgentSessionEnd.Lost => "lost: the session stopped heartbeating before the skill wrote a finished result",
        AgentSessionEnd.Interrupted => "interrupted: Sindri stopped before the skill wrote a finished result",
        AgentSessionEnd.Idle => "idle: the agent sat idle at its prompt with no finished result",
        AgentSessionEnd.UsageLimit => "usage limit: the agent stopped on its usage limit before the skill wrote a finished result",
        AgentSessionEnd.SwitchRequested => "switch: the session was closed for a switch before the skill wrote a finished result",
        AgentSessionEnd.Exit or AgentSessionEnd.Limit or null or _ => "exit: the agent exited without a finished result in its result file",
    };

    /// <summary>What a closed skill session ends with.</summary>
    internal sealed record SkillFinish(string? Input, AgentNodeEnding Ending, string? Outcome, NodeRunAddress Address, AgentNodeClosed Closed)
    {
        /// <summary>True for a skill that pushes.</summary>
        public bool Pushes { get; init; }

        /// <summary>The branch the launch worked on, when not the node's own.</summary>
        public string? Branch { get; init; }
    }
}
