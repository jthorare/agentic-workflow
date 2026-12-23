using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.Graph.Rerun;

/// <summary>
/// Reads the branch a step took from its own stored row (<see cref="RerunPlan.Branches"/>). Four block types leave by named branches: an invariant_gate (pass or fail from its stored 'passed'), a command_gate (succeeded, failed or refused from 'executed' and 'exitCode'), a condition stores
/// its 'result' (true or false) and an ask_owner stores who answered, 'timeout' when nobody did (ConditionBlock, AskOwnerBlock.Resolve); a run_skill step by what its stored outcome says, and every other step by 'out'.
/// </summary>
internal static class RerunBranches
{
    // why: the block type names, not the block classes: Graph.Rerun stays a leaf namespace and never reaches Graph.Blocks
    private const string Condition = "condition";
    private const string AskOwner = "ask_owner";
    private const string Timeout = "timeout";
    private const string NoCode = "no_code";

    internal static IReadOnlyList<string>? Of(GraphNode node, IReadOnlyList<NodeRun> rows)
    {
        if (rows.FirstOrDefault(static r => r.Status == NodeRunStatus.Succeeded) is not { } row)
        {
            return [];
        }

        if (string.Equals(node.Type, Condition, StringComparison.Ordinal))
        {
            return OfCondition(row.Output);
        }

        if (string.Equals(node.Type, AskOwner, StringComparison.Ordinal))
        {
            return OfAskOwner(row.Output);
        }

        return node.Type switch
        {
            "invariant_gate" => OfInvariantGate(row.Output),
            "command_gate" => OfCommandGate(row.Output),
            "run_skill" => OfSkill(row.Output),
            _ => ["out"],
        };
    }

    // why: what the walk took (GraphAgentLoop.TakenBy): done-without-code took no handle, an unchanged or closed PR left by that branch alone, and any other outcome by 'out' and its own name
    private static IReadOnlyList<string> OfSkill(string? output)
    {
        if (Parse(output)?["outcome"] is not JsonValue value || !value.TryGetValue<string>(out var outcome))
        {
            return ["out"];
        }

        return outcome switch
        {
            NoCode => [],
            "noChange" or "prClosed" => [outcome],
            "out" => ["out"],
            _ => ["out", outcome],
        };
    }

    private static List<string>? OfCondition(string? output)
    {
        if (Parse(output)?["result"] is JsonValue value && value.TryGetValue<bool>(out var result))
        {
            return [result ? "true" : "false"];
        }

        return null;
    }

    private static List<string>? OfInvariantGate(string? output) =>
        Parse(output)?["passed"] is JsonValue value && value.TryGetValue<bool>(out var passed) ? [passed ? "pass" : "fail"] : null;

    private static List<string>? OfCommandGate(string? output)
    {
        var parsed = Parse(output);
        if (parsed?["executed"] is not JsonValue ran || !ran.TryGetValue<bool>(out var executed))
        {
            return null;
        }

        var ok = parsed["exitCode"] is JsonValue code && code.TryGetValue<int>(out var exit) && exit == 0;
        return [!executed ? "refused" : ok ? "succeeded" : "failed"];
    }

    private static List<string>? OfAskOwner(string? output)
    {
        if (Parse(output)?["answeredBy"] is JsonValue value && value.TryGetValue<string>(out var by))
        {
            return [string.Equals(by, Timeout, StringComparison.Ordinal) ? Timeout : "answered"];
        }

        return null;
    }

    private static JsonObject? Parse(string? output)
    {
        if (output is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(output) as JsonObject;
        }
        catch (JsonException)   // boundary: a stored output that is not JSON says no branch
        {
            return null;
        }
    }
}
