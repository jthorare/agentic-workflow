using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

// How a session that ended turns into the node's outcome.
internal sealed partial class GraphAgentLoop
{
    // The agent's reported outputs plus what closing the run measured, as the node's succeeded outcome.
    private static GraphBlockOutcome Succeeded(string? input, string? reported, string branch, AgentNodeClosed closed)
    {
        var values = ((JsonObject?)JsonNode.Parse(reported ?? "{}") ?? []).ToDictionary(static p => p.Key, static p => p.Value?.DeepClone(), StringComparer.Ordinal);
        var result = RunAgentOutput.Compose(values, new AgentNodeEnd(branch, closed.Commit, closed.AgentSession, closed.Tokens, closed.EmptyDiff));
        var output = new JsonObject();
        foreach (var (name, value) in result.Outputs)
        {
            output[name] = value?.DeepClone();
        }

        // why: Fit keeps an output over 64 KB as parseable JSON; the walk then records the node with 'Truncated' set (#3419)
        var fitted = StoredJson.Fit(output.ToJsonString());
        var fitInput = StoredJson.Fit(input);
        return new GraphBlockOutcome(NodeRunStatus.Succeeded, fitInput.Text, fitted.Text, result.Taken, Error: null, Truncated: fitted.Cut);
    }

    // The session ended with no report: an exit, a lost heartbeat or an idle agent may still have left every declared output in its output folder; a sandbox limit or a refused report may not.
    private static async Task<AgentNodeEnding> Ended(Task<AgentSessionState> watch, AgentNodeRef reference, AgentLaunched launched, string launch)
    {
        AgentSessionState state;
        try
        {
            state = await watch.ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return new AgentNodeEnding(Outputs: null, $"lost: the watch of the session failed: {e.InnerException?.Message ?? e.Message}");
        }

        if (Unrecoverable(state) is { } failure)
        {
            return new AgentNodeEnding(Outputs: null, failure, state.Refused ? FailureOutputOf(state.Detail, files: null) : null);
        }

        var recovered = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.RecoverAsync(new AgentNodeRecover(reference, launched.Worktree ?? string.Empty, launched.RunDirectory, launch)), _agentRead).ConfigureAwait(true);
        if (recovered.Outputs is not null)
        {
            return new AgentNodeEnding(recovered.Outputs, Failure: null);
        }

        return new AgentNodeEnding(Outputs: null, NoReport(state, recovered), FailureOutputOf(refusedReport: null, recovered.Files), Continuable: state.EndedAs is AgentSessionEnd.UsageLimit or AgentSessionEnd.SwitchRequested);
    }
}
