using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Loops;

namespace Aw.Sindri.Core.Graph.Validation;

public sealed partial class GraphValidator
{
    // why: serve starts that re-run after the run ended, with nobody there, so a step it can't start from is refused while someone can still fix it
    private static void RerunsOnAnswer(GraphSpec spec, GraphStructure structure, IReadOnlyList<LoopShape> loops, List<GraphFinding> found)
    {
        foreach (var node in spec.Nodes.Where(static n => string.Equals(n.Type, "ask_owner", StringComparison.Ordinal)))
        {
            if (AskOwnerBlock.RerunFrom(node.Config) is not { } from)
            {
                continue;
            }

            var id = node.Id.Value;
            if (string.Equals(from, id, StringComparison.Ordinal) || !structure.Upstream(id).Contains(from))
            {
                found.Add(Found.At("GRAPH-RERUN-001", id, "config.rerunFrom", $"'rerunFrom' names '{from}', which does not run before '{id}'", "name a step that runs before the question"));
            }
            else if (loops.Any(l => l.PerItem.Any(n => string.Equals(n.Id.Value, id, StringComparison.Ordinal) || string.Equals(n.Id.Value, from, StringComparison.Ordinal))))
            {
                found.Add(Found.At("GRAPH-RERUN-001", id, "config.rerunFrom", $"'{id}' or '{from}' runs once per item of a for_each, so a re-run can't start there", "move the question and 'rerunFrom' outside the for_each"));
            }
        }
    }
}
