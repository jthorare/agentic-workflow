using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Features.WorkflowResume;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>Synthetic fixture harness for exact-once workflow resume tests (issue 5252).</summary>
internal sealed class WorkflowResumeHarness
{
    public static readonly WorkflowId Workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    public static readonly WorkflowSlug Slug = WorkflowSlug.From("oncall-deploy");
    public static readonly NodeId AskNode = NodeId.From("ask");
    public static readonly BoardId Board = BoardId.From("brd-1");
    public static readonly BoardCardId Card = BoardCardId.From("crd-1");
    public static readonly WorktreeId Worktree = WorktreeId.From("wt_000000000001");
    public static readonly ItemId Item = ItemId.From("ITM-00000000000000000000000000000001");

    public FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    public InMemoryWorkflowStore Workflows { get; }

    public InMemoryWorkflowRunStore Runs { get; }

    public FakeGraphRunAnswerer Answerer { get; } = new();

    public SliceHarness Slice { get; } = new();

    public ViewsHarness Views { get; } = new();

    public SwitchStub Switch { get; } = new();

    public BranchReaderStub BranchReader { get; } = new();

    public WorkflowResumeDeliveryGate Gate { get; } = new();

    public WorkflowResumeLedgerCursor Cursor { get; } = new();

    public CallerContext OwnerCallerContext { get; } = new CallerContextBuilder().Human().Client(ClientLabel.Cli).Build();

    public WorkflowResumeHarness()
    {
        Workflows = new InMemoryWorkflowStore(Clock);
        Runs = new InMemoryWorkflowRunStore(Clock);
    }

    public ResumeWorkflowService CreateService(CallerContext? caller = null, IGraphRunAnswerer? answerer = null)
    {
        var store = new WorkflowResumeLedger(Slice.Store, Slice.Held, Slice.Events, new RedactingScrubber(Redactor.Default), Cursor);
        var guards = new WorkflowResumeGuards(Workflows, Runs, Views.Views, store, BranchReader, Clock);
        var deliverer = new WorkflowResumeDeliverer(guards, store, answerer ?? Answerer);
        return new ResumeWorkflowService(guards, store, deliverer, new FixedCallerContextAccessor(caller ?? OwnerCallerContext), Switch, Gate);
    }

    public WorkflowResumeReconciler CreateReconciler(IGraphRunAnswerer? answerer = null, Core.Views.IProjectorStatus? projector = null)
    {
        var store = new WorkflowResumeLedger(Slice.Store, Slice.Held, Slice.Events, new RedactingScrubber(Redactor.Default), Cursor);
        var guards = new WorkflowResumeGuards(Workflows, Runs, Views.Views, store, BranchReader, Clock);
        var deliverer = new WorkflowResumeDeliverer(guards, store, answerer ?? Answerer);
        return new WorkflowResumeReconciler(guards, store, deliverer, Switch, Gate, projector);
    }

    public static GraphSpec SimpleSpec() =>
        new(Version: 1, Name: "On-call deploy", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(AskNode, "ask_owner", Title: "Approve deploy?", new JsonObject { ["question"] = "Deploy?" }),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), "out", AskNode)]);

    public async Task<(LeaseGrant Grant, WorkflowRun Run, long QuestionSequence)> SeedWaitingRun(
        CancellationToken ct,
        int occurrence = 1,
        IReadOnlyList<string>? choices = null,
        DateTimeOffset? timeoutAt = null,
        ItemId? itemId = null,
        int? loopItem = null,
        string? batchWorkflow = null,
        string? triggerJson = null,
        bool humanOnly = false)
    {
        var grant = await Slice.HoldLease();
        if ((await Workflows.Get(Workflow, ct)).IsError)
        {
            _ = (await Workflows.Create(Workflow, Slug, SimpleSpec(), "owner", ct)).Value;
            _ = (await Workflows.Activate(Workflow, 1, ct)).Value;
        }

        var run = new WorkflowRun(WorkflowRunId.Of(Slug, 1, occurrence), Workflow, 1, triggerJson ?? "{\"kind\":\"manual\"}",
            WorkflowRunStatus.Running, Outputs: null, Error: null, itemId, Clock.GetUtcNow(), EndedAt: null);
        _ = (await Runs.Insert(run, ct)).Value;
        _ = (await Runs.RecordNodeRun(new NodeRun(run.Id, AskNode, loopItem ?? 0, NodeRunStatus.Running,
            Input: null, Output: null, Truncated: false, Error: null, Usage: null), ct)).Value;

        var question = new WorkflowQuestionPayload(run.Id, AskNode, "Ship release?", choices ?? ["ship", "hold"], Default: null, timeoutAt, "service:workflow")
        {
            Item = loopItem,
            BatchWorkflow = batchWorkflow,
            HumanOnly = humanOnly,
        };
        var appended = (await Slice.Store.Append(Slice.Events.Entry(EventTypes.WorkflowQuestion, question,
            WorkflowResumeKeys.Question(run.Id, AskNode, loopItem)), grant, ct)).Value;
        return (grant, run, appended.Sequence);
    }

    public async Task SeedCardAndWorktree(
        bool handsOff = false,
        long version = 1,
        string branch = "feat/deploy-fix",
        string? issueKey = "ENG-101")
    {
        await Views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(Card, Board, "in_progress", "Deploy fix", issueKey, PrimaryPr: null));
        if (handsOff || version > 1)
        {
            await Views.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(Card, handsOff, version));
        }

        await Views.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(Worktree, "acme/app", "/tmp/wt-deploy-fix", branch, Session: null, Card, PrimaryPr: null));
        if (issueKey is not null)
        {
            var cmd = CommandId.From(new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1));
            await Views.Fold(EventTypes.ItemCreated, new ItemCreated(cmd, Item, "Deploy fix", RepoName.From("app"), Link: null, Body: null, Owner: null), Item);
            await Views.Fold(EventTypes.ItemLinked, new ItemLinked(cmd, Item, RecordKey.From("linear:issue/" + issueKey), ItemAlias.From(issueKey)), Item);
        }
    }

    internal sealed class SwitchStub : IWorkflowResumeSwitch
    {
        public bool Off { get; set; }
    }

    internal sealed class BranchReaderStub : IWorktreeBranchReader
    {
        public string? OverrideBranch { get; set; }

        public ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<string?>>(OverrideBranch ?? worktree.Branch);
    }
}
