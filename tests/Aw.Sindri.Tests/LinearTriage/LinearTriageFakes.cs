using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>Shared in-memory fakes for Linear triage and on-call intake tests (#5249).</summary>
internal static class LinearTriageFakes
{
    internal static async Task<InMemoryWorkflowStore> ActiveBugToPr(TimeProvider clock)
    {
        var workflows = new InMemoryWorkflowStore(clock);
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("bug-to-pr");
        var spec = new GraphSpec(
            Version: 1,
            Name: "bug-to-pr",
            Description: null,
            Concurrency: null,
            Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])],
            Edges: []);
        _ = await workflows.Create(id, slug, spec, "owner", CancellationToken.None);
        _ = await workflows.Activate(id, 1, CancellationToken.None);
        return workflows;
    }

    internal sealed class RecordingGraphStarter : IGraphRunStarter
    {
        internal List<GraphStartRequest> Started { get; } = [];

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            Started.Add(request);
            return ValueTask.FromResult<Result<GraphStart>>(new GraphStart(GraphStartKind.Started, WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence)));
        }
    }

    internal sealed class MemoryTriageStore : ILinearTriageStore
    {
        private DateTimeOffset? _baseline;
        private readonly Dictionary<string, LinearTriageRecord> _decisions = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, LinearTriageReceipt> _receipts = new(StringComparer.Ordinal);
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LinearTriageStateSnapshot>>(new LinearTriageStateSnapshot(
                _baseline,
                new Dictionary<string, LinearTriageRecord>(_decisions, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, LinearTriageReceipt>(_receipts, StringComparer.Ordinal),
                new HashSet<string>(_seen, StringComparer.Ordinal)));

        public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken)
        {
            _decisions[record.IssueKey] = record;
            _receipts[receipt.ClientKey] = receipt;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken)
        {
            _baseline ??= at;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken)
        {
            _ = _seen.Add(deliveryKey);
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }
}
