using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardTies;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Items;
using Aw.Sindri.Features.OpenItem;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.StartSession;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.OpenItem;

/// <summary>Which board card a person's open or resume names (issue 6774): the agent it starts belongs to that card.</summary>
[Lane(TestLane.Unit)]
public sealed class OpenItemCardTests : IDisposable
{
    private static readonly RepoName _repo = RepoName.From("demo");
    private static readonly LaunchId _earlier = LaunchId.From("LCH-" + new string('0', 31) + "9");

    private readonly FakeGraphLaunchRuns _launches = new();
    private OpenRequests? _requests;

    public void Dispose() => _requests?.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_resume_of_a_cards_own_agent_names_its_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _launches.Tie(_earlier, card);
        await Ended(rig, run: null);

        var opened = await Open(rig, LaunchMode.Resume);

        Assert.Equal(card, opened.Card);
        Assert.True(opened.CardKnown);
    }

    [Fact]
    public async Task A_resume_of_a_steps_agent_names_the_card_of_its_run()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        await Ended(rig, (await rig.Fire(card, 1)).Value.RunId);

        var opened = await Open(rig, LaunchMode.Resume);

        Assert.Equal(card, opened.Card);
        Assert.False(opened.CardKnown);   // the run has the card from its payload only
    }

    [Fact]
    public async Task A_resume_of_a_stamped_steps_agent_knows_the_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var trigger = $$"""{"kind":"board","payload":{"cardId":"{{card.Value}}"},"boardCard":"{{card.Value}}"}""";
        var run = await rig.Starter.Start(new GraphStartRequest(CardGateRig.Workflow, CardGateRig.Slug, Revision: 1, Occurrence: 1, trigger, GraphConcurrency.Unlimited), Token);
        await Ended(rig, run.Value.RunId);

        var opened = await Open(rig, LaunchMode.Resume);

        Assert.Equal(card, opened.Card);
        Assert.True(opened.CardKnown);
    }

    [Fact]
    public async Task An_open_on_the_work_item_one_card_holds_names_that_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        await rig.H.Boards.CatchUp();
        var item = WorkItemOf(card);
        await Item(rig, item, link: null);

        var opened = await Open(rig, LaunchMode.Open, item);

        Assert.Equal(card, opened.Card);
        Assert.True(opened.CardKnown);
    }

    [Fact]
    public async Task An_open_on_an_item_a_card_holds_by_issue_key_only_names_it_without_knowing_it()
    {
        const string Issue = "0b0b0b0b-0b0b-4b0b-8b0b-0b0b0b0b0b0b";
        var rig = await CardGateRig.Start();
        var card = (await rig.H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(Issue) ?? throw new InvalidOperationException(Issue), "Linked"), Token)).Value.Card.Id;
        await rig.H.Boards.CatchUp();
        await Item(rig, A.FirstItemId, RecordKey.From("linear:issue/" + Issue));

        var opened = await Open(rig, LaunchMode.Open);

        Assert.Equal(card, opened.Card);
        Assert.False(opened.CardKnown);
    }

    [Fact]
    public async Task An_open_on_a_work_item_no_card_holds_names_none()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Card("a");
        await rig.H.Boards.CatchUp();
        await Item(rig, A.FirstItemId, link: null);

        var opened = await Open(rig, LaunchMode.Open);

        Assert.Null(opened.Card);
    }

    [Fact]
    public async Task An_open_on_a_work_item_two_cards_hold_names_none()
    {
        const string Issue = "0b0b0b0b-0b0b-4b0b-8b0b-0b0b0b0b0b0b";
        var rig = await CardGateRig.Start();
        var own = await rig.Card("a");
        _ = (await rig.H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(Issue) ?? throw new InvalidOperationException(Issue), "Linked"), Token)).Value;
        await rig.H.Boards.CatchUp();
        var item = WorkItemOf(own);
        await Item(rig, item, RecordKey.From("linear:issue/" + Issue));

        var opened = await Open(rig, LaunchMode.Open, item);

        Assert.Null(opened.Card);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_card_a_run_on_the_item_names_is_known_only_when_the_run_is_stamped(bool stamped)
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        await rig.H.Boards.CatchUp();
        await Item(rig, A.FirstItemId, link: null);
        var trigger = $$"""{"kind":"manual","payload":{"cardId":"{{card.Value}}"}{{(stamped ? $",\"boardCard\":\"{card.Value}\"" : string.Empty)}}}""";
        var run = WorkflowRunId.From("nightly@1:1");
        var id = WorkflowId.From("WF-" + new string('0', 32));
        await rig.H.Boards.Views.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, id, Revision: 1, trigger, "owner", WorkflowRunMode.Live), A.FirstItemId);

        var opened = await Open(rig, LaunchMode.Open);

        Assert.Equal(card, opened.Card);
        Assert.Equal(stamped, opened.CardKnown);
    }

    private static ItemId WorkItemOf(BoardCardId card) => LaunchCards.WorkItemOf(card, _repo);

    private static Task Item(CardGateRig rig, ItemId item, RecordKey? link) =>
        rig.H.Boards.Views.Fold(EventTypes.ItemCreated, new ItemCreated(rig.H.Boards.Views.Slice.Ids.New<CommandId>(), item, "Ship it", _repo, link, Body: null, Owner: null), item);

    private static async Task Ended(CardGateRig rig, WorkflowRunId? run)
    {
        var views = rig.H.Boards.Views;
        await Item(rig, A.FirstItemId, link: null);
        await views.Request(_earlier);
        await views.Start(_earlier, session: SessionId.From("sess-1"), run: run?.Value, node: run is null ? null : "work");
        await views.End(launch: _earlier);
    }

    private async Task<ItemOpenRequested> Open(CardGateRig rig, LaunchMode mode, ItemId? item = null)
    {
        var h = rig.H.Boards.Views;
        var launches = new LaunchViews(h.Views);
        _requests = new OpenRequests(h.Slice.Clock);
        var agents = new AgentCatalog([AgentEntries.ClaudeCode]);
        var service = new OpenItemService(new OpenChecks(new ViewItemResolver(h.Views), launches, _requests, h.Slice.Clock, new LaunchCards(_launches, rig.Runs, h.Views)),
            new OpenTarget(h.Slice.Profiles, new AgentPicker(agents, new FakeStartChecks(), h.Slice.Profiles), agents, new FixedLaunchSpend()),
            h.Slice.Held, h.Slice.Store, h.Slice.Events, h.Slice.Ids, h.Slice.Callers);
        using var human = h.Slice.Callers.Enter(A.Caller().Human().Build());

        var request = A.OpenItemRequest().InMode(mode).Build() with { Item = new ItemRef(item ?? A.FirstItemId, Alias: null) };
        var result = await service.Handle(request, Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return h.Slice.Events.Payload<ItemOpenRequested>(h.Slice.Store.Events.Last(static e => string.Equals(e.Envelope.Type, EventTypes.ItemOpenRequested, StringComparison.Ordinal))).Value;
    }
}
