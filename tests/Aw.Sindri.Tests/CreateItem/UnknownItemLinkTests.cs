using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.CreateItem;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.CreateItem;

/// <summary>
/// An 'item.linked' must name an item the ledger created (issue 5259). A test run's fenced 'create_item' hands on a made-up item id, and the repair pass of issue 2588 took any 'itemId' in a
/// node output as a made item: it appended a link the items view can't fold, and the projector stalled on it for good. The writer must skip an item that was never created, and the fold must
/// get past such a link when the ledger already holds one.
/// </summary>
public sealed class UnknownItemLinkTests
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-" + new string('1', 32));
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@1:1");
    private static readonly NodeId _node = NodeId.From("make");
    private static readonly ItemId _neverMade = ItemId.From("ITM-" + new string('9', 32));

    private readonly SliceHarness _h = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly InMemoryWorkflowStore _workflows;

    public UnknownItemLinkTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _workflows = new InMemoryWorkflowStore(_clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private CreateItemService Items(ILedgerStore ledger) => new(_h.Profiles, _h.Held, ledger, _h.Events, _h.Ids, _h.Callers);

    private WorkflowItemMaker Maker(ILedgerStore ledger) => new(Items(ledger), _h.Callers, _runs);

    private RunItemRepair Repair(ILedgerStore? ledger = null) => new(_workflows, _runs, _h.Held, new RunItemLinker(_runs, ledger ?? _h.Store, _h.Held, _h.Events, _h.Callers, _h.Ids));

    private async Task Seed(string mode)
    {
        _ = await _h.HoldLease();
        var spec = new GraphSpec(Version: 1, Name: "Nightly", Description: null, Concurrency: null, Resources: null, Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await _workflows.Create(_workflow, WorkflowSlug.From("nightly"), spec, "owner", Token)).Value;
        _ = (await _runs.Insert(new WorkflowRun(_run, _workflow, 1, """{"kind":"manual"}""", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null, mode), Token)).Value;
    }

    private async Task NodeOutput(ItemId item) =>
        _ = (await _runs.RecordNodeRun(new NodeRun(_run, _node, 0, NodeRunStatus.Succeeded, Input: null, $$"""{"itemId":"{{item.Value}}"}""", Truncated: false, Error: null, Usage: null), Token)).Value;

    /// <summary>An item a person made: the ledger has its 'item.created', and nothing links it to the run.</summary>
    private async Task<ItemId> RealItem()
    {
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());
        var made = await Items(_h.Store).Handle(A.CreateItemRequest().Build(), Token);
        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
        return made.Value.ItemId;
    }

    private List<LedgerEvent> Links() => [.. _h.Store.Events.Where(static e => e.Envelope.Type == EventTypes.ItemLinked)];

    private async Task<ItemId?> RunItem() => (await _runs.Get(_run, Token)).Value.ItemId;

    [Fact, Trait("Lane", "unit")]
    public async Task A_test_runs_made_up_item_gets_no_link_and_no_run_item_at_the_runs_end()
    {
        await Seed(WorkflowRunMode.Test);
        // the fenced port, as a test run's 'create_item' node calls it: nothing is created, the id is made up from the title
        _ = GraphTestRecorder.Begin();
        ItemMade made;
        try
        {
            made = (await GraphFence.CreateItem(Maker(_h.Store)).Create(new ItemToCreate(_run, "Fix the gate", Repo: null, Body: null, LinearIssue: null), Token)).Value;
        }
        finally
        {
            GraphTestRecorder.End();
        }

        Assert.DoesNotContain(_h.Store.Events, static e => e.Envelope.Type == EventTypes.ItemCreated);   // the fence held: there is no such item
        await NodeOutput(made.ItemId);

        var repaired = await Repair().RepairRun(_run, Token);   // what the run's finish calls (GraphRunItemRepair.AfterFinish)

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        Assert.Empty(Links());
        Assert.Null(await RunItem());
        Assert.Equal(0, repaired.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_test_run_that_names_a_real_item_links_nothing_either()
    {
        // the guard: the item is there, so only the run's mode keeps the link out
        await Seed(WorkflowRunMode.Test);
        var real = await RealItem();
        await NodeOutput(real);

        var repaired = await Repair().RepairRun(_run, Token);

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        Assert.Empty(Links());
        Assert.Null(await RunItem());
        Assert.Equal(0, repaired.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_ledger_read_that_fails_fails_the_repair_and_is_not_taken_for_an_unknown_item()
    {
        await Seed(WorkflowRunMode.Live);
        var real = await RealItem();
        await NodeOutput(real);

        var failed = await Repair(new ReadFailingLedger(_h.Store)).RepairRun(_run, Token);

        Assert.True(failed.IsError);
        Assert.Equal(ReadFailingLedger.Failure.Code, failed.Error.Code);
        Assert.Empty(Links());
        Assert.Null(await RunItem());

        var repaired = await Repair().RepairRun(_run, Token);   // the ledger reads again

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        Assert.Equal(real.Value, Assert.Single(Links()).Item);
        Assert.Equal(real, await RunItem());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_live_runs_output_naming_an_item_that_was_never_created_gets_no_link_and_no_run_item(bool atServeStart)
    {
        // why: any succeeded node's 'itemId' is read, and a live re-run of a test run restores the test run's made-up id (issue 5218)
        await Seed(WorkflowRunMode.Live);
        await NodeOutput(_neverMade);

        var repaired = atServeStart ? await Repair().RepairAll(Token) : await Repair().RepairRun(_run, Token);

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        Assert.Empty(Links());
        Assert.Null(await RunItem());
        Assert.Equal(0, repaired.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_real_item_beside_an_unknown_one_still_gets_its_link_and_is_the_runs_item()
    {
        await Seed(WorkflowRunMode.Live);
        await NodeOutput(_neverMade);
        var real = (await Maker(new LinkRefusingLedger(_h.Store)).Create(new ItemToCreate(_run, "one", Repo: null, Body: null, LinearIssue: null), Token)).Value.ItemId;
        _ = (await _runs.RecordNodeRun(new NodeRun(_run, _node, 1, NodeRunStatus.Succeeded, Input: null, $$"""{"itemId":"{{real.Value}}"}""", Truncated: false, Error: null, Usage: null), Token)).Value;

        var repaired = await Repair().RepairRun(_run, Token);

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        Assert.Equal(real.Value, Assert.Single(Links()).Item);
        Assert.Equal(real, await RunItem());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_created_item_whose_link_was_refused_still_gets_it()
    {
        // the guard: the repair of issue 2588 keeps working for an item the ledger did create
        await Seed(WorkflowRunMode.Live);
        var real = (await Maker(new LinkRefusingLedger(_h.Store)).Create(new ItemToCreate(_run, "one", Repo: null, Body: null, LinearIssue: null), Token)).Value.ItemId;
        await NodeOutput(real);
        Assert.Empty(Links());

        var repaired = await Repair().RepairRun(_run, Token);

        Assert.True(repaired.IsSuccess, repaired.IsError ? repaired.Error.ToString() : null);
        var link = Assert.Single(Links());
        Assert.Equal((real.Value, "sindri:run/" + _run.Value), (link.Item, _h.Events.Payload<ItemLinked>(link).Value.Record.Value));
        Assert.Equal(real, await RunItem());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_views_get_past_a_recorded_link_for_an_item_with_no_row_and_fold_the_next_event()
    {
        // the event shape of the stalled ledger: a run link, written by the repair pass, about an item no 'item.created' made
        var real = ItemId.From("ITM-" + new string('1', 32));
        var ghostLink = Recorded.Of(_h.Events, EventTypes.ItemLinked, new ItemLinked(_h.Ids.New<CommandId>(), _neverMade, RecordKey.From("sindri:run/" + _run.Value), Alias: null), 1, _neverMade);
        var created = Recorded.Of(_h.Events, EventTypes.ItemCreated, new ItemCreated(_h.Ids.New<CommandId>(), real, "Ship it", Repo: null, Link: null, Body: null, Owner: null), 2, real);
        var views = new InMemoryViewStore(SliceHarness.Json);
        _ = await views.Open(ViewSchema.Version, Token);

        var applied = (await views.Apply([ghostLink, created], Projections(), _clock.GetUtcNow(), Token)).Value;

        Assert.Null(applied.Stall);
        Assert.Equal((2L, null), (applied.State.Cursor, applied.State.StalledAt));
        Assert.NotNull((await views.Get<ItemRow>(ViewNames.Items, real.Value, Token)).Value);
        Assert.Null((await views.Get<ItemRow>(ViewNames.Items, _neverMade.Value, Token)).Value);   // the link makes no item
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_state_change_for_an_item_with_no_row_still_stalls_the_views()
    {
        // the guard: only the link is passed over; a state change with no item is a real fault and stays loud
        var changed = Recorded.Of(_h.Events, EventTypes.ItemStateChanged, new ItemStateChanged(_h.Ids.New<CommandId>(), _neverMade, ItemState.New, ItemState.Done, 2, Reason: null), 1, _neverMade);
        var views = new InMemoryViewStore(SliceHarness.Json);
        _ = await views.Open(ViewSchema.Version, Token);

        var applied = (await views.Apply([changed], Projections(), _clock.GetUtcNow(), Token)).Value;

        Assert.NotNull(applied.Stall);
        Assert.Equal((1L, SindriErrors.ViewsStalled.Code), (applied.Stall.Sequence, applied.Stall.Code));
    }

    private IProjection[] Projections() =>
        [new ItemsProjection(_h.Events, new PassThroughScrubber()), new ItemAliasesProjection(_h.Events), new ItemLinksProjection(_h.Events), new ItemTimelineProjection(SliceHarness.Json, new PassThroughScrubber())];
}
