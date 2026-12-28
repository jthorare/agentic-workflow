namespace Aw.Sindri.Core.Graph.Validation;

public sealed partial class GraphValidator
{
    // issue 6050: 'maxRuns' counts the places of a queue; 0 would never start a run, and the other modes have no queue to wait in
    private static void MaxRuns(GraphSpec spec, List<GraphFinding> found)
    {
        if (spec.MaxRuns is not { } max)
        {
            return;
        }

        if (max < 1)
        {
            found.Add(new GraphFinding("GRAPH-CONCURRENCY-001", GraphSeverity.Error, [], "maxRuns", "maxRuns must be a whole number above 0: how many runs may work at the same time", "set maxRuns to a number such as 2, or remove it"));
        }
        else if (!string.Equals(spec.Concurrency, "queue", StringComparison.Ordinal))
        {
            found.Add(new GraphFinding("GRAPH-CONCURRENCY-001", GraphSeverity.Error, [], "maxRuns", "maxRuns needs concurrency 'queue': runs over the limit wait in the queue", "set concurrency to queue, or remove maxRuns"));
        }
    }
}
