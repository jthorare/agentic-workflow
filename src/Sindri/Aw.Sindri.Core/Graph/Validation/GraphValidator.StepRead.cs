using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Core.Graph.Validation;

public sealed partial class GraphValidator
{
    private static readonly string[] _agentSteps = ["run_agent", "run_skill"];

    // why: 'from' of an open_draft_pr node names a step by its id, so the reference checks don't see it. It gets the checks a reference gets, so a branch never goes out before its step has finished.
    private static void StepRead(NodeScope scope, List<GraphFinding> found)
    {
        if (NamedStep(scope.Node) is { } step && StepProblem(scope, step) is { } problem)
        {
            found.Add(Found.At(problem.Code, scope.Node.Id.Value, "config.from", problem.Message, problem.Fix));
        }
    }

    // why null for a missing name or a reference: that is the block's own finding (OpenDraftPrBlock.CheckConfig)
    private static string? NamedStep(GraphNode node) =>
        string.Equals(node.Type, OpenDraftPrBlock.TypeName, StringComparison.Ordinal) && ConfigValues.Text(node.Config["from"])?.Trim() is { Length: > 0 } step && !ConfigValues.IsReference(step)
            ? step
            : null;

    private static (string Code, string Message, string Fix)? StepProblem(NodeScope scope, string step)
    {
        var id = scope.Node.Id.Value;
        if (!scope.Structure.Has(step))
        {
            return ("GRAPH-REF-003", $"'from' names the step '{step}', which does not exist", "use the id of the agent step whose branch goes out");
        }

        if (!scope.Upstream.Contains(step))
        {
            return ("GRAPH-REF-001", $"'from' names the step '{step}', which is not upstream of '{id}', so its branch may not be finished when '{id}' runs", $"connect '{step}' before '{id}'");
        }

        if (scope.Loops.Find(l => l.Body.Any(b => string.Equals(b.Id.Value, step, StringComparison.Ordinal))) is { } loop && !loop.Repeats(scope.Node.Id))
        {
            return ("GRAPH-REF-001", $"'from' names the step '{step}', which runs inside the for_each '{loop.ForEach.Id.Value}', so it has a branch per item and '{id}' can't tell which one goes out", $"put '{id}' inside the same for_each, after '{step}'");
        }

        if (!scope.Structure.RunsWhenever(id, step))
        {
            return ("GRAPH-REF-001", $"'from' names the step '{step}', which does not run on every path to '{id}' (a path to '{id}' skips it)", $"put '{id}' on the branch that '{step}' runs on");
        }

        return _agentSteps.Contains(scope.Structure.Find(step)?.Type, StringComparer.Ordinal)
            ? null
            : ("GRAPH-REF-002", $"'from' names '{step}', which is not an agent step, so it has no branch", "name a run_agent or run_skill step of this workflow");
    }
}
