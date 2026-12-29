using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Core.Graph.Validation;

public sealed partial class GraphValidator
{
    private const int MaxCrons = 6;

    private void Node(GraphNode node, List<GraphFinding> found)
    {
        var id = node.Id.Value;
        if (node.OnFailure is { } onFailure && !string.Equals(onFailure, "stop", StringComparison.Ordinal) && !string.Equals(onFailure, "continue", StringComparison.Ordinal) && !string.Equals(onFailure, "skip-item", StringComparison.Ordinal))
        {
            found.Add(Found.At("GRAPH-NODE-003", id, "onFailure", $"'{onFailure}' is not an 'onFailure' value", "write 'stop' (halt the run when this node fails, the default), 'continue' (keep walking) or 'skip-item' (on a for_each body node: drop the item and go on with the next)"));
        }

        Effect(node, found);

        if (!context.Blocks.TryGetValue(node.Type, out var block))
        {
            found.Add(Found.At("GRAPH-BLOCK-001", id, "type", $"there is no block type '{node.Type}'", $"use one of: {string.Join(", ", context.Blocks.Keys.Order(StringComparer.Ordinal))}"));
            return;
        }

        ContinuePath(node, block, found);
        WeakerEffect(node, block, found);

        foreach (var (field, problem) in block.Config.Check(node.Config))
        {
            found.Add(Found.At("GRAPH-CONFIG-001", id, "config." + field, $"'{field}' {problem}", $"fix it as the {node.Type} block's example shows: {block.Example}"));
        }

        foreach (var (field, problem) in block.CheckConfig(node.Config))
        {
            found.Add(Found.At("GRAPH-CONFIG-001", id, "config." + field, $"'{field}' {problem}", $"fix it as the {node.Type} block's example shows: {block.Example}"));
        }

        if (string.Equals(node.Type, "schedule", StringComparison.Ordinal))
        {
            Crons(node, found);
        }

        if (string.Equals(node.Type, "code", StringComparison.Ordinal))
        {
            CodeBody(node, found);
        }

        Names(node, found);
    }

    private static void Effect(GraphNode node, List<GraphFinding> found)
    {
        if (node.Effect is { } effect && !GraphEffect.IsKnown(effect))
        {
            found.Add(Found.At("GRAPH-NODE-006", node.Id.Value, "effect", $"'{effect}' is not an 'effect' value: use read, keyed, checked or once", "write 'read' (changes nothing outside), 'keyed' (a second call does nothing), 'checked' (the block can look first) or 'once' (ask the owner), or remove 'effect'"));
        }
    }

    private static void WeakerEffect(GraphNode node, IGraphBlockType block, List<GraphFinding> found)
    {
        if (node.Effect is { } effect && GraphEffect.IsKnown(effect) && !block.AllowsEffect(effect))
        {
            found.Add(Found.At("GRAPH-NODE-007", node.Id.Value, "effect", $"'{node.Id.Value}' says effect '{effect}', which is weaker than the {node.Type} block's '{block.Effect}'", $"write '{block.Effect}' or a stricter word (read, keyed, checked, once), or remove 'effect'"));
        }
    }

    // why: a failed node takes no named branch, so a node with only named outputs has nowhere to continue and every node after it would be skipped (#3003)
    private static void ContinuePath(GraphNode node, IGraphBlockType block, List<GraphFinding> found)
    {
        if (string.Equals(node.OnFailure, "continue", StringComparison.Ordinal) && !block.OutputsFor(node.Config).BranchNames.Contains("out", StringComparer.Ordinal))
        {
            found.Add(Found.At("GRAPH-NODE-004", node.Id.Value, "onFailure", $"'{node.Id.Value}' is a {node.Type}, so it has no single path to continue on when it fails", "remove onFailure continue, or add a step after both branches"));
        }
    }

    private void Crons(GraphNode node, List<GraphFinding> found)
    {
        var crons = StringsOf(node.Config["cron"]).ToList();
        var timezone = StringsOf(node.Config["timezone"]).FirstOrDefault();
        // why: StringsOf drops a value that is not a string, so a number or list looked absent and the cron passed (#3759)
        if (node.Config["timezone"] is { } zone && !(zone is JsonValue v && v.TryGetValue<string>(out var name) && name.Length > 0))
        {
            found.Add(Found.At("GRAPH-CRON-001", node.Id.Value, "config.timezone", "the timezone must be a timezone name written as text", "write a timezone name such as America/Los_Angeles"));
        }

        if (node.Config["cron"] is { } raw && !CronIsText(raw))
        {
            found.Add(Found.At("GRAPH-CRON-001", node.Id.Value, "config.cron", "the cron must be text, or a list of text", "write five fields (minute hour day month weekday), such as \"0 7 * * 1-5\""));
        }

        if (crons.Count > MaxCrons)
        {
            found.Add(Found.At("GRAPH-CRON-001", node.Id.Value, "config.cron", $"a schedule takes up to {MaxCrons} crons, this has {crons.Count}", "split it into two workflows or merge the crons"));
        }

        foreach (var problem in crons.Select(cron => context.CronProblem(cron, timezone)).OfType<string>())
        {
            found.Add(Found.At("GRAPH-CRON-001", node.Id.Value, "config.cron", problem, "write five fields (minute hour day month weekday) and a timezone name such as America/Los_Angeles"));
        }
    }

    private void Names(GraphNode node, List<GraphFinding> found)
    {
        if (string.Equals(node.Type, "run_agent", StringComparison.Ordinal) || string.Equals(node.Type, "run_skill", StringComparison.Ordinal))
        {
            Lookup(node, new NameCheck("repo", context.World.Repo, "GRAPH-REPO", "repo"), found);
            Lookup(node, new NameCheck("readOnlyRepos", context.World.Repo, "GRAPH-REPO", "repo"), found);
            AgentTarget(node, found);
        }

        Lookup(node, new NameCheck("connection", context.World.Connection, "GRAPH-NAME", "connection"), found);
        Lookup(node, new NameCheck("connections", context.World.Connection, "GRAPH-NAME", "connection"), found);   // a 'run_agent' node names its connections as a list (PR 7)
        Lookup(node, new NameCheck("memory", context.World.Memory, "GRAPH-NAME", "memory"), found);
    }

    // why: a node with no 'agent' runs on the profile's workflow.agent.target (AgentNodeLaunching.AgentOf); with neither, the first run fails at launch (SND-LAUNCH-003), so say so before activate (#2986)
    private void AgentTarget(GraphNode node, List<GraphFinding> found)
    {
        if (context.AgentTarget == GraphLookup.Known || NamesAgent(node))
        {
            return;
        }

        var id = node.Id.Value;
        found.Add(context.AgentTarget == GraphLookup.Unknown
            ? Found.Gap("GRAPH-AGENT-001", [id], $"node '{id}' names no 'agent' and the profile has no workflow.agent.target, so it has no agent to run", "run `sindri profile set workflow.agent.target <id>`, or set 'agent' on the node")
            : new GraphFinding("GRAPH-AGENT-002", GraphSeverity.Warning, [id], "config.agent", $"could not check which agent node '{id}' runs on yet", "check by hand that the profile sets workflow.agent.target, or set 'agent' on the node"));
    }

    // why: a 'run_agent' node's empty 'agent' is the editor's "The order decides", which names none
    private static bool NamesAgent(GraphNode node) => node.Config["agent"] is { } agent
        && !(string.Equals(node.Type, "run_agent", StringComparison.Ordinal) && agent is JsonValue value && value.TryGetValue<string>(out var name) && name.Length == 0);

    private static void Lookup(GraphNode node, NameCheck check, List<GraphFinding> found)
    {
        // why: a name that is itself a reference can't be checked before the run
        foreach (var name in StringsOf(node.Config[check.Field]).Where(n => !n.Contains("{{", StringComparison.Ordinal)))
        {
            var answer = check.Ask(name);
            if (answer != GraphLookup.Known)
            {
                found.Add(Unanswered(node.Id.Value, check, name, answer));
            }
        }
    }

    private static GraphFinding Unanswered(string node, NameCheck check, string name, GraphLookup answer) => answer == GraphLookup.Unknown
        ? Found.At(check.Code + "-001", node, "config." + check.Field, $"there is no {check.What} '{name}'", $"use a {check.What} that exists, or add '{name}' first")
        : new GraphFinding(check.Code + "-002", GraphSeverity.Warning, [node], "config." + check.Field, $"could not check {check.What} '{name}' yet", $"check by hand that {check.What} '{name}' exists");

    private static bool CronIsText(JsonNode raw) => raw switch
    {
        JsonArray list => list.All(static e => e is JsonValue v && v.TryGetValue<string>(out _)),
        JsonValue value => value.TryGetValue<string>(out _),
        _ => false,
    };

    private static IEnumerable<string> StringsOf(JsonNode? node) => node switch
    {
        JsonArray list => list.OfType<JsonValue>().Select(static v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>(),
        JsonValue value when value.TryGetValue<string>(out var text) => [text],
        _ => [],
    };

    private readonly record struct NameCheck(string Field, Func<string, GraphLookup> Ask, string Code, string What);
}
