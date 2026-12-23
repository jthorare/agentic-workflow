using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Loops;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>Why a run can't be re-run from a step, and which steps the new run restores and runs.</summary>
internal static class RerunRefusals
{
    internal static Error? Refusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored, IReadOnlyList<NodeRun> rows) =>
        LoopRefusal(spec, from) ?? UpstreamRefusal(spec, from, restored) ?? BranchRefusal(spec, from, rows);

    // why: a step inside a for_each body runs once per item; restoring the loop's own row and then running one body step alone would skip the loop. The owner re-runs from the for_each step.
    private static Error? LoopRefusal(GraphSpec spec, NodeId from)
    {
        foreach (var node in spec.Nodes.Where(static n => string.Equals(n.Type, LoopBody.ForEachType, StringComparison.Ordinal)))
        {
            if (LoopBody.Find(spec, node.Id) is { IsSuccess: true } loop && loop.Value.PerItem.Any(n => n.Id == from))
            {
                return SindriErrors.GraphInvalid.With($"'{from.Value}' runs once per item of '{node.Id.Value}'; re-run from '{node.Id.Value}' instead");
            }
        }

        return null;
    }

    // why: a step before the chosen one is taken from the source run; one that failed, never ran, or was skipped only because the walk halted is not, so the chosen step would read nothing
    private static Error? UpstreamRefusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored)
    {
        var missing = RerunPlan.Before(spec, from).Where(n => !restored.Contains(n)).Take(1).ToList();
        return missing.Count == 0
            ? null
            : SindriErrors.GraphRerunUpstreamNotDone.With($"'{missing[0].Value}' comes before '{from.Value}' and did not succeed in that run; re-run from '{missing[0].Value}' instead");
    }

    // why: the walk opens the edge from a restored step into the chosen one, but a parent skipped on a dead branch has no output, so '{{p.*}}' in the chosen step would resolve empty. One parent that ran is enough.
    private static Error? BranchRefusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeRun> rows)
    {
        var parents = spec.Edges.Where(e => e.To == from).Select(static e => e.From).Distinct().ToList();
        if (parents.Count == 0 || parents.Exists(p => rows.Any(r => r.NodeId == p && r.Status == NodeRunStatus.Succeeded)))
        {
            return null;
        }

        // why: the way out is the skipped step whose own parent ran: re-running from it opens that edge on purpose and runs the branch down to the chosen step (#4495)
        var instead = FirstSkippedWithParentThatRan(spec, parents, rows);
        return instead is { } step
            ? SindriErrors.GraphRerunBranchNotTaken.With($"'{step.Value}' was skipped in that run, because the branch to it was not taken, so '{from.Value}' would run with nothing from it; re-run from '{step.Value}' instead, which runs that branch on purpose")
            : SindriErrors.GraphRerunBranchNotTaken.With($"'{parents[0].Value}' was skipped in that run, because the branch to it was not taken, so '{from.Value}' would run with nothing from it; re-run from a step on the branch that ran");
    }

    // Climbs from the chosen step's parents through steps that did not succeed; the one step with a parent that succeeded is where to re-run from. Null when there is none or more than one.
    private static NodeId? FirstSkippedWithParentThatRan(GraphSpec spec, IReadOnlyList<NodeId> parents, IReadOnlyList<NodeRun> rows)
    {
        var ran = rows.Where(static r => r.Status == NodeRunStatus.Succeeded).Select(static r => r.NodeId).ToHashSet();
        var (seen, queue, found) = (new HashSet<NodeId>(), new Queue<NodeId>(parents), new List<NodeId>());
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (ran.Contains(node) || !seen.Add(node))
            {
                continue;
            }

            var above = spec.Edges.Where(e => e.To == node).Select(static e => e.From).Distinct().ToList();
            if (above.Exists(ran.Contains))
            {
                found.Add(node);
            }
            else
            {
                above.ForEach(queue.Enqueue);
            }
        }

        return found.Count == 1 ? found[0] : null;
    }

    internal static Result<RerunPlanned> Split(WorkflowRecord record, GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored, IReadOnlyList<NodeRun> rows)
    {
        var cut = rows.FirstOrDefault(r => restored.Contains(r.NodeId) && r.Truncated);
        if (cut is not null)
        {
            return SindriErrors.GraphOutputTruncated.With(CutAdvice(spec, from, cut.NodeId));
        }

        return new RerunPlanned(record, spec, restored, [.. spec.Nodes.Select(static n => n.Id).Where(id => !restored.Contains(id))], [.. rows.Where(r => restored.Contains(r.NodeId))]);
    }

    // why: re-running from a cut step restores the chosen step's inputs only when the cut step comes before it; a cut step on a side branch can't be fixed that way, and the advice would run neither
    private static string CutAdvice(GraphSpec spec, NodeId from, NodeId cut)
    {
        var head = $"the output of '{cut.Value}' was cut at 64 KB in that run, so it can't be restored; ";
        return RerunPlan.Before(spec, from).Contains(cut)
            ? head + $"re-run from '{cut.Value}' instead"
            : head + $"'{cut.Value}' does not come before '{from.Value}', so re-running from '{cut.Value}' would not run '{from.Value}'";
    }
}
