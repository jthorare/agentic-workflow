using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Preloaded node runs and graph specs keyed by run id and workflow revision for one board read.</summary>
internal sealed record CardRunStepLookup(
    Dictionary<string, IReadOnlyList<NodeRun>> NodeRunsByRun,
    Dictionary<(WorkflowId Workflow, int Revision), GraphSpec?> SpecsByRevision)
{
    internal static CardRunStepLookup Empty { get; } = new(new Dictionary<string, IReadOnlyList<NodeRun>>(StringComparer.Ordinal), []);

    /// <summary>The open question of each run that has one.</summary>
    internal Dictionary<string, string> Questions { get; } = new(StringComparer.Ordinal);

    internal string? QuestionFor(WorkflowRunRow run) => Questions.GetValueOrDefault(run.Id.Value);

    internal IReadOnlyList<NodeRun> NodesFor(WorkflowRunRow run) =>
        NodeRunsByRun.TryGetValue(run.Id.Value, out var rows) ? rows : [];

    internal GraphSpec? SpecFor(WorkflowRunRow run) =>
        SpecsByRevision.TryGetValue((run.WorkflowId, run.Revision), out var spec) ? spec : null;
}
