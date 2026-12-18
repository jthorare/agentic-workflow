using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>Shared workflow helpers for Linear triage and on-call intake tests (#5249).</summary>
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
        private readonly FakeLinearTriageStore _inner = new();

        public ValueTask<Result<LinearTriageStateSnapshot>> Read(CancellationToken cancellationToken) => _inner.Read(cancellationToken);

        public ValueTask<Result<Unit>> RecordAction(LinearTriageRecord record, LinearTriageReceipt receipt, CancellationToken cancellationToken) =>
            _inner.RecordAction(record, receipt, cancellationToken);

        public ValueTask<Result<Unit>> MarkOnCallBaseline(DateTimeOffset at, CancellationToken cancellationToken) =>
            _inner.MarkOnCallBaseline(at, cancellationToken);

        public ValueTask<Result<Unit>> RecordOnCallDelivery(string deliveryKey, CancellationToken cancellationToken) =>
            _inner.RecordOnCallDelivery(deliveryKey, cancellationToken);
    }
}
