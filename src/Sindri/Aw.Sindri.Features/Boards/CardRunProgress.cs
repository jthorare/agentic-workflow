using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Builds live step progress, current active step, and session heartbeat metadata for <see cref="BoardCardRunSummary"/>.</summary>
internal static class CardRunProgress
{
    private const string Pending = "pending";
    private const string Running = "running";
    private const string Waiting = "waiting";
    private const string Succeeded = "succeeded";
    private const string Failed = "failed";
    private const string Skipped = "skipped";
    private const string Cancelled = "cancelled";

    private static readonly HashSet<string> _triggerTypes = new(StringComparer.Ordinal)
    {
        "manual", "schedule", "connection_event", "workflow_call",
    };

    internal static BoardCardRunSummary Enrich(BoardCardRunSummary summary, CardRunProgressInput input)
    {
        var steps = BuildSteps(input);
        var (currentId, currentTitle, currentStartedAt) = ResolveCurrentStep(input, steps);
        var (lastActivityAt, staleAfterSeconds) = ResolveActivity(input);
        int? completed = steps is { Count: > 0 } ? steps.Count(IsCompletedStep) : null;
        int? total = steps is { Count: > 0 } ? steps.Count : null;

        return summary with
        {
            CurrentStepId = currentId,
            CurrentStepTitle = currentTitle,
            CurrentStepStartedAt = currentStartedAt,
            CompletedSteps = completed,
            TotalSteps = total,
            LastActivityAt = lastActivityAt,
            StaleAfterSeconds = staleAfterSeconds,
            Steps = steps,
            Parked = input.Active && IsParked(input),
        };
    }

    // every step the run is at only waits on a clock or on a pull request
    private static bool IsParked(CardRunProgressInput input)
    {
        var at = input.NodeRuns.Where(static r => r.Status is NodeRunStatus.Running or NodeRunStatus.Waiting).ToList();
        return at.Count > 0 && at.TrueForAll(r => input.Spec?.Nodes.FirstOrDefault(n => n.Id == r.NodeId)?.Type is "wait" or PrWaitBlock.TypeName);
    }

    internal static DateTimeOffset? ValidTime(DateTimeOffset? time) =>
        time is { } t && t != default ? t : null;

    private static List<BoardCardRunStep>? BuildSteps(CardRunProgressInput input)
    {
        var byNode = CollapseNodeRuns(input.NodeRuns);
        if (input.Spec is { Nodes.Count: > 0 } spec)
        {
            return BuildSpecSteps(input, spec, byNode);
        }

        if (byNode.Count == 0)
        {
            return null;
        }

        return [.. OrderedRows(byNode).Select(kv => StepFromRow(kv.Key, kv.Key.Value, kv.Value, IsWaitingLaunchNode(input, kv.Key)))];
    }

    private static List<BoardCardRunStep> BuildSpecSteps(CardRunProgressInput input, GraphSpec spec, Dictionary<NodeId, NodeRun> byNode)
    {
        var triggerIds = spec.Nodes.Where(static n => _triggerTypes.Contains(n.Type)).Select(static n => n.Id).ToHashSet();
        var included = spec.Nodes.Where(n => !triggerIds.Contains(n.Id)).ToList();
        if (included.Count == 0)
        {
            included = [.. spec.Nodes];
            triggerIds.Clear();
        }

        var ordered = OrderNodes(included, spec.Edges);
        var placed = new HashSet<NodeId>();
        var list = new List<BoardCardRunStep>(ordered.Count);
        foreach (var node in ordered)
        {
            _ = placed.Add(node.Id);
            list.Add(BuildSpecNodeStep(input, node, byNode));
        }

        foreach (var (nodeId, row) in OrderedRows(byNode))
        {
            if (!placed.Contains(nodeId) && !triggerIds.Contains(nodeId))
            {
                list.Add(StepFromRow(nodeId, nodeId.Value, row, IsWaitingLaunchNode(input, nodeId)));
            }
        }

        return list;
    }

    private static BoardCardRunStep BuildSpecNodeStep(CardRunProgressInput input, GraphNode node, Dictionary<NodeId, NodeRun> byNode)
    {
        var title = TitleOf(node);
        if (byNode.TryGetValue(node.Id, out var row))
        {
            return StepFromRow(node.Id, title, row, IsWaitingLaunchNode(input, node.Id));
        }

        if (input.Active && string.Equals(input.LaunchNode, node.Id.Value, StringComparison.Ordinal))
        {
            return new BoardCardRunStep(node.Id, title, input.Waiting ? Waiting : Running, input.FallbackStartedAt);
        }

        return new BoardCardRunStep(node.Id, title, Pending);
    }

    private static (NodeId? Id, string? Title, DateTimeOffset? StartedAt) ResolveCurrentStep(CardRunProgressInput input, List<BoardCardRunStep>? steps) =>
        input.Active ? ResolveActiveStep(input, steps)
        : IsStoppedStatus(input.Run.Status) ? ResolveStoppedStep(input, steps)
        : (null, null, null);

    private static (NodeId? Id, string? Title, DateTimeOffset? StartedAt) ResolveActiveStep(CardRunProgressInput input, List<BoardCardRunStep>? steps)
    {
        if (FindActiveStep(steps, input.LaunchNode) is { } activeStep)
        {
            return (activeStep.Id, activeStep.Title, activeStep.StartedAt ?? input.FallbackStartedAt);
        }

        if (input.LaunchNode is { } launchNode)
        {
            NodeId? parsed = NodeId.TryFrom(launchNode, out var id) ? id : null;
            return (parsed, LookupTitle(input.Spec, launchNode), input.FallbackStartedAt);
        }

        if (input.Run.LastNodeId is { } last && !IsTriggerNode(input.Spec, last))
        {
            return (last, LookupTitle(input.Spec, last.Value), ValidTime(input.Run.StartedAt));
        }

        return (null, null, null);
    }

    private static (NodeId? Id, string? Title, DateTimeOffset? StartedAt) ResolveStoppedStep(CardRunProgressInput input, List<BoardCardRunStep>? steps)
    {
        if (FindStoppedStep(steps, input.Run.Status) is { } stopped)
        {
            return (stopped.Id, stopped.Title, stopped.StartedAt);
        }

        return input.Run.LastNodeId is { } last && !IsTriggerNode(input.Spec, last)
            ? (last, LookupTitle(input.Spec, last.Value), null)
            : (null, null, null);
    }

    private static BoardCardRunStep? FindActiveStep(List<BoardCardRunStep>? steps, string? launchNode)
    {
        if (steps is not { Count: > 0 })
        {
            return null;
        }

        var byLaunch = launchNode is not null
            ? steps.FirstOrDefault(s => string.Equals(s.Id.Value, launchNode, StringComparison.Ordinal) && IsStepActive(s.Status))
            : null;

        // why: the card says "Needs you", so the step it names is the one that waits, not a session running beside it
        return (byLaunch?.Status == Waiting ? byLaunch : null)
            ?? steps.FirstOrDefault(static s => string.Equals(s.Status, Waiting, StringComparison.Ordinal))
            ?? byLaunch
            ?? steps.FirstOrDefault(static s => string.Equals(s.Status, Running, StringComparison.Ordinal));
    }

    private static BoardCardRunStep? FindStoppedStep(List<BoardCardRunStep>? steps, string runStatus)
    {
        if (steps is not { Count: > 0 })
        {
            return null;
        }

        return steps.LastOrDefault(s => string.Equals(s.Status, runStatus, StringComparison.Ordinal))
            ?? steps.LastOrDefault(static s => IsStoppedStatus(s.Status));
    }

    private static (DateTimeOffset? LastActivityAt, int? StaleAfterSeconds) ResolveActivity(CardRunProgressInput input)
    {
        if (!input.Active || input.Launch is not { } launch)
        {
            return (null, null);
        }

        var beat = ValidTime(input.Liveness?.LastBeat(launch.Id));
        var prompted = ValidTime(input.LaunchFiles?.PromptedAt(launch.Id));
        var launchStarted = ValidTime(launch.OutcomeAt) ?? ValidTime(launch.RequestedAt);
        var activity = PickActivityTime(input, launch.Id, beat, prompted, launchStarted);
        return (activity, (int)LaunchRules.LostAfter.TotalSeconds);
    }

    private static DateTimeOffset? PickActivityTime(CardRunProgressInput input, LaunchId launchId, DateTimeOffset? beat, DateTimeOffset? prompted, DateTimeOffset? launchStarted)
    {
        var files = input.LaunchFiles;
        var turnEnded = ValidTime(files?.TurnEndedAt(launchId));
        if (input.Waiting)
        {
            return turnEnded ?? Latest(beat, prompted, launchStarted);
        }

        var turnIdle = files?.ToolRunning(launchId) == true ? null : (turnEnded ?? ValidTime(files?.TurnFailedAt(launchId)));
        return turnIdle is { } idleAt ? Latest(idleAt, prompted) : Latest(beat, prompted, launchStarted);
    }

    private static Dictionary<NodeId, NodeRun> CollapseNodeRuns(IReadOnlyList<NodeRun> rows)
    {
        var best = new Dictionary<NodeId, NodeRun>();
        foreach (var row in rows.OrderBy(static r => r.ItemIndex).ThenBy(static r => r.StartedAt ?? DateTimeOffset.MinValue))
        {
            if (!best.TryGetValue(row.NodeId, out var existing) || ShouldReplace(row, existing))
            {
                best[row.NodeId] = row;
            }
        }

        return best;
    }

    private static bool ShouldReplace(NodeRun candidate, NodeRun existing)
    {
        var candPriority = Priority(candidate.Status);
        var existPriority = Priority(existing.Status);
        return candPriority != existPriority ? candPriority > existPriority : candidate.ItemIndex >= existing.ItemIndex;
    }

    private static int Priority(NodeRunStatus status) => status switch
    {
        NodeRunStatus.Waiting => 4,
        NodeRunStatus.Running => 3,
        NodeRunStatus.Failed => 2,
        NodeRunStatus.Succeeded or NodeRunStatus.Skipped or NodeRunStatus.Cancelled => 1,
        _ => 0,
    };

    private static string NodeStatusWord(NodeRunStatus status) => status switch
    {
        NodeRunStatus.Running => Running,
        NodeRunStatus.Waiting => Waiting,
        NodeRunStatus.Succeeded => Succeeded,
        NodeRunStatus.Failed => Failed,
        NodeRunStatus.Skipped => Skipped,
        NodeRunStatus.Cancelled => Cancelled,
        _ => Pending,
    };

    private static BoardCardRunStep StepFromRow(NodeId id, string title, NodeRun row, bool forceWaiting)
    {
        var status = forceWaiting ? Waiting : NodeStatusWord(row.Status);
        double? seconds = row.StartedAt is { } begun && row.EndedAt is { } end ? Math.Max(0, (end - begun).TotalSeconds) : null;
        return new BoardCardRunStep(id, title, status, ValidTime(row.StartedAt), ValidTime(row.EndedAt), seconds);
    }

    private static IOrderedEnumerable<KeyValuePair<NodeId, NodeRun>> OrderedRows(Dictionary<NodeId, NodeRun> byNode) =>
        byNode.OrderBy(static kv => kv.Value.StartedAt ?? DateTimeOffset.MaxValue).ThenBy(static kv => kv.Key.Value, StringComparer.Ordinal);

    private static List<GraphNode> OrderNodes(List<GraphNode> nodes, IReadOnlyList<GraphEdge> allEdges)
    {
        var known = nodes.Select(static n => n.Id).ToHashSet();
        var edges = allEdges.Where(e => known.Contains(e.From) && known.Contains(e.To) && e.From != e.To).ToList();
        var placed = new HashSet<NodeId>();
        var pending = new List<GraphNode>(nodes);
        var ordered = new List<GraphNode>(nodes.Count);
        while (pending.Count > 0)
        {
            var ready = pending.FindIndex(n => edges.Where(e => e.To == n.Id).All(e => placed.Contains(e.From)));
            var index = ready < 0 ? 0 : ready;
            var next = pending[index];
            _ = placed.Add(next.Id);
            ordered.Add(next);
            pending.RemoveAt(index);
        }

        return ordered;
    }

    private static bool IsWaitingLaunchNode(CardRunProgressInput input, NodeId nodeId) =>
        input.Waiting && string.Equals(input.LaunchNode, nodeId.Value, StringComparison.Ordinal);

    private static string TitleOf(GraphNode node) => !string.IsNullOrWhiteSpace(node.Title) ? node.Title : node.Id.Value;

    private static string LookupTitle(GraphSpec? spec, string nodeId) =>
        spec?.Nodes.FirstOrDefault(n => string.Equals(n.Id.Value, nodeId, StringComparison.Ordinal)) is { } found ? TitleOf(found) : nodeId;

    private static bool IsTriggerNode(GraphSpec? spec, NodeId id) =>
        spec is not null && spec.Nodes.Any(n => n.Id == id && _triggerTypes.Contains(n.Type));

    private static bool IsCompletedStep(BoardCardRunStep step) =>
        string.Equals(step.Status, Succeeded, StringComparison.Ordinal) || string.Equals(step.Status, Skipped, StringComparison.Ordinal);

    private static bool IsStepActive(string status) =>
        string.Equals(status, Running, StringComparison.Ordinal) || string.Equals(status, Waiting, StringComparison.Ordinal);

    private static bool IsStoppedStatus(string status) =>
        string.Equals(status, Failed, StringComparison.Ordinal) || string.Equals(status, Cancelled, StringComparison.Ordinal);

    private static DateTimeOffset? Latest(params DateTimeOffset?[] times) =>
        times.Where(static t => t is { } value && value != default).Max();
}
