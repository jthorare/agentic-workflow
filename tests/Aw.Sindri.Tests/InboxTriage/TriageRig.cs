using System.Globalization;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.InboxTriage;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>
/// The inbox triage over an in-memory ledger and views: an 'inbox-triage' workflow, the question runs it answers (a run of 'morning-check' asks), the activation record and the real
/// answer delivery over a fake workflow engine. A test records exactly the facts it is about.
/// </summary>
internal sealed class TriageRig
{
    internal static readonly WorkflowId Triage = WorkflowId.From("WF-00000000000000000000000000000001");
    internal static readonly WorkflowSlug TriageSlug = WorkflowSlug.From("inbox-triage");
    internal static readonly WorkflowSlug Asker = WorkflowSlug.From("morning-check");
    internal static readonly NodeId Ask = NodeId.From("ask");

    private int _runs;
    private int _seeds;

    private TriageRig()
    {
        Workflows = new InMemoryWorkflowStore(V.Slice.Clock);
        Runs = new InMemoryWorkflowRunStore(V.Slice.Clock);
    }

    internal ViewsHarness V { get; } = new();

    internal SliceHarness Slice => V.Slice;

    internal InMemoryWorkflowStore Workflows { get; }

    internal InMemoryWorkflowRunStore Runs { get; }

    internal FakeGraphRunAnswerer Answerer { get; } = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<TriageRig> Start(string slug = "inbox-triage")
    {
        var rig = new TriageRig();
        _ = await rig.Slice.HoldLease();
        var spec = new GraphSpec(Version: 1, Name: "Inbox triage", Description: null, Concurrency: "unlimited", Resources: null, Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await rig.Workflows.Create(Triage, WorkflowSlug.From(slug), spec, "owner", Token)).Value;
        return rig;
    }

    /// <summary>Turns revision 1 on, as the activate slice does: the store first, then the event with who asked.</summary>
    internal async Task Activate(string by = "human:cli", int revision = 1)
    {
        _ = (await Workflows.Activate(Triage, revision, Token)).Value;
        await Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(Triage, TriageSlug, revision, SpecHash: null, by), string.Create(CultureInfo.InvariantCulture, $"test.activated:{by}:{revision}"));
    }

    /// <summary>Records <paramref name="count"/> activations of other workflows, so the scan for the triage workflow's own has to read past a page.</summary>
    internal async Task ActivateOthers(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var other = WorkflowId.From(string.Create(CultureInfo.InvariantCulture, $"WF-{i + 100:D32}"));
            await Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(other, WorkflowSlug.From("other"), 1, SpecHash: null, "human:cli"), string.Create(CultureInfo.InvariantCulture, $"test.noise:{i}"));
        }
    }

    /// <summary>A running run of the triage workflow's revision 1.</summary>
    internal async Task<WorkflowRunId> TriageRun(string mode = WorkflowRunMode.Live) => await Insert(Triage, TriageSlug, mode);

    /// <summary>A running run of another workflow, waiting on a question.</summary>
    internal async Task<WorkflowRunId> AskerRun() => await Insert(WorkflowId.From("WF-00000000000000000000000000000002"), Asker, WorkflowRunMode.Live);

    /// <summary>The question of <paramref name="run"/>'s 'ask' node, in the ledger and folded into the views; returns its triage key.</summary>
    internal async Task<string> Question(WorkflowRunId run, string text, params string[] choices)
    {
        var payload = new WorkflowQuestionPayload(run, Ask, text, choices, Default: null, TimeoutAt: null, "service:workflow");
        await V.Fold(EventTypes.WorkflowQuestion, payload);
        return Core.Triage.TriageRules.KeyOf(run, Ask, item: null);
    }

    /// <summary>A question exactly as the test built it (a declared action, an item), folded into the views; returns its triage key.</summary>
    internal async Task<string> Question(WorkflowQuestionPayload payload)
    {
        await V.Fold(EventTypes.WorkflowQuestion, payload);
        return Core.Triage.TriageRules.KeyOf(payload.Run, payload.Node, payload.Item);
    }

    /// <summary>A low-risk question that is Held, as a dispatch failure or a missing row would leave it; the fold alone never makes one, so the row is seeded. Returns its triage key.</summary>
    internal async Task<string> HeldLowRisk(WorkflowRunId run, int? item = null)
    {
        var row = new Core.Triage.InboxTriageRow(run, Ask, item, Core.Triage.TriageState.Held, Core.Triage.TriageRisk.Low, "Which style?", ["short", "long"], AnsweredBy: null, Slice.Clock.GetUtcNow());
        var key = Core.Triage.TriageRules.KeyOf(run, Ask, item);
        _ = (await V.Views.Open(Core.Views.ViewSchema.Version, Token)).Value;
        var applied = (await V.Views.Apply([Recorded.Of(Slice.Events, "test.seed", new TriageReopened(key), 9_000 + ++_seeds)], [new SeedProjection(key, row)], Slice.Clock.GetUtcNow(), Token)).Value;
        Assert.Null(applied.Stall);
        return key;
    }

    private sealed class SeedProjection(string key, Core.Triage.InboxTriageRow row) : Core.Views.IProjection
    {
        public IReadOnlyList<string> Views => [Core.Views.ViewNames.InboxTriage];

        public bool Handles(string eventType) => string.Equals(eventType, "test.seed", StringComparison.Ordinal);

        public async ValueTask<Result<Unit>> Apply(Core.Ledger.LedgerEvent recorded, Core.Views.IViewRows rows, CancellationToken cancellationToken) =>
            await rows.Put(Core.Views.ViewNames.InboxTriage, key, row, cancellationToken).ConfigureAwait(false);
    }

    internal TriageAuthority Authority() => new(Runs, Workflows, Slice.Store, Slice.Events);

    internal TriageAnswerPort Port() =>
        new(Authority(), V.Views, new QuestionDelivery(Runs, new QuestionAsks(V.Views, Slice.Store, Slice.Events), new AnswerRoutes(Answerer, new NoCardReplies()), Slice.Store, Slice.Held, Slice.Events, new RedactingScrubber(Redactor.Default)));

    // why: the rig holds the lease from Start
    private async Task Record<TPayload>(string type, TPayload payload, string key) =>
        _ = (await Slice.Store.Append(Slice.Events.Entry(type, payload, key), Slice.Held.Current!, Token)).Value;

    private async Task<WorkflowRunId> Insert(WorkflowId workflow, WorkflowSlug slug, string mode)
    {
        var run = new WorkflowRun(WorkflowRunId.Of(slug, 1, ++_runs), workflow, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, Slice.Clock.GetUtcNow(), EndedAt: null, mode);
        return (await Runs.Insert(run, Token)).Value.Id;
    }
}
