using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Resources;
using Temporalio.Activities;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What a step does before its block starts: it reads, and makes sure of the declared resources, which may happen twice. A stop here leaves the step for the next start (issue 7119).</summary>
internal sealed partial class GraphBlockActivities
{
    /// <summary>Reads what the block needs. The outcome says why the block can't run; without one the node is ready.</summary>
    private async Task<(GraphBlockOutcome? Refused, Ready? Ready)> Prepare(WorkflowRunId run, NodeId node, int itemIndex, CancellationToken cancel)
    {
        var row = GraphFailures.Value(await runs.Get(run, cancel).ConfigureAwait(false));
        var spec = GraphFailures.Value(await workflows.GetRevision(row.WorkflowId, row.Revision, cancel).ConfigureAwait(false)).Spec;
        var graphNode = spec.Nodes.FirstOrDefault(n => n.Id == node) ?? throw new ApplicationFailureException($"the spec has no node '{node.Value}'", nonRetryable: true);
        if (blocks.Find(graphNode.Type) is not { } block)
        {
            return (Failed(input: null, SindriErrors.GraphUnknownBlock.With($"this build has no block '{graphNode.Type}'")), null);
        }

        // why: a node reads index 0 rows and its own item's rows only, so a loop of N items reads O(N) rows in all, not O(N squared)
        var nodeRuns = GraphFailures.Value(await runs.NodeRunsForItem(run, itemIndex, cancel).ConfigureAwait(false));
        var (loop, loopFailure) = itemIndex > 0 ? Loop(new GraphNodeScope(row, spec, nodeRuns, loop: null), spec, node, itemIndex) : (null, null);
        if (loopFailure is not null)
        {
            return (loopFailure, null);
        }

        var scope = new GraphNodeScope(row, spec, nodeRuns, loop);
        var config = GraphConfig.Interpolate(graphNode.Config, scope.Lookup);
        if (Cut(scope, config) is { } cutConfig)
        {
            return (cutConfig, null);   // why: the config read an output the store cut at 64 KB; the block never runs on a partial value
        }

        if (Continued(scope, config) is { } continuedConfig)
        {
            return (continuedConfig, null);   // why: the config read a node that failed and continued (#3235); the block never runs on a value that is not there
        }

        return await Provision(row, spec, new Prepared(graphNode, block, scope, config), itemIndex, cancel).ConfigureAwait(false);
    }

    private async Task<(GraphBlockOutcome? Refused, Ready? Ready)> Provision(WorkflowRun row, GraphSpec spec, Prepared node, int itemIndex, CancellationToken cancel)
    {
        var (graphNode, _, scope, config) = node;
        // why: idempotent, so it runs before every node and the activity keeps no state across a retry; each call is a workflow read plus one ledger upsert transaction (a 20-node run makes 20), acceptable because a graph declares no disk, so a repeat changes no data and creates no files
        var test = string.Equals(row.Mode, WorkflowRunMode.Test, StringComparison.Ordinal);
        var ensured = test ? ProvisionedResources.None : await _resources.Ensure(row.WorkflowId, spec, cancel).ConfigureAwait(false);   // why: a test run creates no folder
        if (ensured.IsError)
        {
            return (Failed(config, ensured.Error), null);
        }

        var context = new BlockContext(row.Id, graphNode.Id, config, (JsonObject)graphNode.Config.DeepClone(), scope.Lookup)
        {
            Peek = scope.Peek,
            Resources = ensured.Value.Env,
            // why: a loop item's batch is a child workflow of the run, so its question names the workflow that waits and the item (items count from 1; 0 is a node outside a loop)
            Item = itemIndex > 0 ? itemIndex : null,
            BatchWorkflow = itemIndex > 0 ? ActivityExecutionContext.Current.Info.WorkflowId : null,
        };
        return (null, new Ready(node, context, itemIndex, test));
    }

    private sealed record Prepared(GraphNode Node, IGraphBlock Block, GraphNodeScope Scope, JsonObject Config);

    private sealed record Ready(Prepared Node, BlockContext Context, int Item, bool Test);
}
