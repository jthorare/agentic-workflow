using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Core.Graph.Validation;

public sealed partial class GraphValidator
{
    // why: a prompt that reads no data and sits right after the trigger asks the model about nothing, so it can only guess (#3509)
    private void PromptReads(GraphSpec spec, GraphStructure structure, List<GraphFinding> found)
    {
        foreach (var node in spec.Nodes.Where(static n => string.Equals(n.Type, "prompt", StringComparison.Ordinal)))
        {
            var id = node.Id.Value;
            if (node.Config["prompt"] is not JsonValue value || !value.TryGetValue<string>(out var question) || question.Contains("{{", StringComparison.Ordinal))
            {
                continue;
            }

            var parents = spec.Edges.Where(e => string.Equals(e.To.Value, id, StringComparison.Ordinal)).Select(static e => e.From.Value).Distinct(StringComparer.Ordinal).ToList();
            if (parents.Count > 0 && parents.TrueForAll(p => structure.Find(p) is { } parent && IsTriggerType(parent.Type)))
            {
                found.Add(new GraphFinding("GRAPH-PROMPT-001", GraphSeverity.Warning, [id], "config.prompt", $"prompt node '{id}' reads no data: its question has no {{{{...}}}} reference and only the trigger runs before it, so the model answers about nothing", $"add a step before '{id}' that fetches the data, then reference its output in the question, such as {{{{step.field}}}}"));
            }
        }
    }

    // why: such a step fails its run when it changes nothing (GraphWalkRules.Routed), which the person should learn before the run
    private void NoChangeExits(GraphSpec spec, List<GraphFinding> found)
    {
        foreach (var node in spec.Nodes)
        {
            var leaving = spec.Edges.Where(e => e.From == node.Id).ToList();
            if (leaving.Count > 0 && !leaving.Exists(static e => string.Equals(e.Output, RunSkillBlock.NoChangeOutcome, StringComparison.Ordinal))
                && context.Blocks.TryGetValue(node.Type, out var block) && block.OutputsFor(node.Config).BranchNames.Contains(RunSkillBlock.NoChangeOutcome, StringComparer.Ordinal))
            {
                var id = node.Id.Value;
                found.Add(new GraphFinding("GRAPH-NOCHANGE-001", GraphSeverity.Warning, [id], "edges", $"'{id}' can end as '{RunSkillBlock.NoChangeOutcome}' and has no edge for it, so a run where it has nothing to change fails", $"add an edge from '{id}' by '{RunSkillBlock.NoChangeOutcome}' to the step that should run then"));
            }
        }
    }
}

