using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.GetNeedsYou;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>Home notices for card workflow runs show the card's title, lead with the agent's summary, open the card, and keep their old text when the card is gone (issue 7235).</summary>
[Lane(TestLane.Unit)]
public sealed class CardNoticeRowsTests
{
    private const string SeedType = "test.card-notice.seed";
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private static readonly BoardId _board = BoardId.From("brd_0123456789abcdef0123456789abcdef");
    private static readonly BoardCardId _cardId = BoardCardId.From("crd_9db1a2b3c4d5e6f70123456789abcdef");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("board-plan-build@1:4");
    private readonly ViewsHarness _views = new();
    private long _sequence = 100;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardRow Card(string title = "Home notice shows title", string? issueKey = "GH-7235", bool archived = false, bool removed = false) =>
        new(_cardId, _board, "In Progress", title, issueKey, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch) { Archived = archived, Removed = removed };

    private static string CardTrigger(BoardCardId card) =>
        new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject { ["cardId"] = card.Value } }.ToJsonString();

    [Fact]
    public async Task A_stored_legacy_card_notice_shows_the_cards_title_leads_with_the_agents_summary_and_opens_the_card()
    {
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build",
            $"feat/fix-7235 {Commit} \u2014 Fixed the Home notice title and added tests. / Independent review: Clean.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.StartsWith("Fixed the Home notice title and added tests.", row.Reason, StringComparison.Ordinal);
        Assert.Contains($"feat/fix-7235 {Commit}", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.Card(_board, _cardId), row.Open.Route);
        Assert.Equal("Open the card", row.Open.Label);
        Assert.Equal(new NeedsYouSubject(SubjectKind.WorkflowRun, SubjectId.From("board-plan-build.1:4")), row.Subject);
    }

    [Theory]
    [InlineData("idle", "Card {id} v1: nothing to do", "#7235 Home notice shows title: nothing to do")]
    [InlineData("expired", "No answer for card {id} v1 in one day. Nothing was built. Start a new plan run.", "No answer for #7235 Home notice shows title in one day. Nothing was built. Start a new plan run.")]
    public async Task Legacy_idle_and_expired_notices_replace_the_internal_id_with_the_cards_title(string node, string rawTemplate, string expected)
    {
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, node, rawTemplate.Replace("{id}", _cardId.Value, StringComparison.Ordinal), "Nothing was built.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(expected, row.Title);
        Assert.Equal(NeedsYouRoutes.Card(_board, _cardId), row.Open.Route);
    }

    [Fact]
    public async Task A_legacy_notice_finds_its_card_from_its_title_when_the_run_row_is_missing()
    {
        await SeedCard(Card(title: "Fix login", issueKey: null));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"fix/login {Commit} \u2014 Fixed login.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("Fix login", row.Title);
        Assert.StartsWith("Fixed login.", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.Card(_board, _cardId), row.Open.Route);
    }

    [Fact]
    public async Task A_new_card_notice_adds_the_issue_number_and_opens_the_card()
    {
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", "Home notice shows title", $"Fixed the notice. / feat/fix-7235 {Commit}");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.Equal($"Fixed the notice. / feat/fix-7235 {Commit}", row.Reason);
        Assert.Equal(NeedsYouRoutes.Card(_board, _cardId), row.Open.Route);
    }

    [Fact]
    public async Task A_notice_keeps_its_old_text_and_run_link_when_its_card_is_gone()
    {
        var oldTitle = $"Card {_cardId.Value} v1 \u2022 board-plan-build";
        var oldBody = $"feat/fix-7235 {Commit} \u2014 Fixed the notice.";
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", oldTitle, oldBody);

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(oldTitle, row.Title);
        Assert.Equal(oldBody, row.Reason);
        Assert.Equal(NeedsYouRoutes.WorkflowRun(_run), row.Open.Route);
    }

    [Fact]
    public async Task A_notice_for_an_archived_card_reads_right_and_keeps_the_run_link()
    {
        await SeedCard(Card(archived: true));
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"feat/fix-7235 {Commit} \u2014 Merged cleanly.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.StartsWith("Merged cleanly.", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.WorkflowRun(_run), row.Open.Route);
    }

    [Fact]
    public async Task Non_card_and_waiting_notices_are_left_unchanged()
    {
        var nightly = WorkflowRunId.From("nightly@3:12");
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await SeedRun(nightly, """{"kind":"schedule"}""");
        await FoldNote(nightly, "tell", "Daily digest", "All green.");
        await _views.Apply([Recorded.Of(_views.Slice.Events, EventTypes.WorkflowNotify,
            new WorkflowNotifyPayload(_run, NodeId.From("build"), "Step build of board-plan-build has waited since 12:00 for its own background command", Body: null, "service:workflow") { Waiting = true }, ++_sequence)]);

        var rows = (await Query()).Rows;

        var digest = Assert.Single(rows, static r => r.Id.Value == "workflow-notify:nightly@3:12:tell");
        Assert.Equal(("Daily digest", "All green.", NeedsYouRoutes.WorkflowRun(nightly)), (digest.Title, digest.Reason, digest.Open.Route));

        var waiting = Assert.Single(rows, static r => r.Id.Value == "workflow-waiting:board-plan-build@1:4:build");
        Assert.Equal(("Step build of board-plan-build has waited since 12:00 for its own background command", NeedsYouRoutes.WorkflowRun(_run)), (waiting.Title, waiting.Open.Route));
    }

    [Fact]
    public async Task Renaming_the_card_moves_the_needs_you_tag_and_updates_the_notice()
    {
        await SeedCard(Card(title: "Old title"));
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"feat/fix-7235 {Commit} \u2014 Done.");
        var first = await Query();
        Assert.Equal("#7235 Old title", Assert.Single(first.Rows).Title);

        await SeedCard(Card(title: "New title"));
        var second = await Query(first.Tag);

        Assert.False(second.NotModified);
        Assert.NotEqual(first.Tag, second.Tag, StringComparer.Ordinal);
        Assert.Equal("#7235 New title", Assert.Single(second.Rows).Title);
    }

    private Task FoldNote(WorkflowRunId run, string node, string title, string? body) =>
        _views.Apply([Recorded.Of(_views.Slice.Events, EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, NodeId.From(node), title, body, "service:workflow"), ++_sequence)]);

    private Task SeedCard(BoardCardRow card) =>
        Seed(t => t.Put(ViewNames.BoardCards, card.Id.Value, card, Token));

    private Task SeedRun(WorkflowRunId run, string trigger) =>
        Seed(t => t.Put(ViewNames.WorkflowRuns, run.Value,
            new WorkflowRunRow(run, _workflow, 1, trigger, "succeeded", Error: null, KnownInstants.Epoch, KnownInstants.Epoch.AddMinutes(1), NodeId.From("tell"), ItemId: null, _sequence), Token));

    private async Task Seed(Func<IViewRows, ValueTask<Result<Unit>>> write)
    {
        var slice = _views.Slice;
        _ = (await _views.Views.Open(ViewSchema.Version, Token)).Value;
        var seed = Recorded.Of(slice.Events, SeedType, new ServiceRan(slice.Ids.New<CommandId>(), ServiceName.From("heartbeat"), slice.Clock.GetUtcNow(), ServiceOutcome.Ok, Code: null), ++_sequence);
        _ = (await _views.Views.Apply([seed], [new SeedRows(write)], slice.Clock.GetUtcNow(), Token)).Value;
    }

    private async Task<GetNeedsYouResponse> Query(string? ifNoneMatch = null)
    {
        var slice = _views.Slice;
        if (slice.Held.Current is null)
        {
            _ = await slice.HoldLease();
        }

        var jobs = new InMemoryJobViews();
        var gate = new McpAutoGate(slice.Profiles, new McpEvents(slice.Held, slice.Store, slice.Events, slice.Callers), new OffSwitch(), jobs);
        var setup = new SetupNotices(jobs, slice.Profiles, new PassScrubber(), slice.Clock, gate, new TurnOnMcpSighting());
        var live = new NeedsYouLiveRows(setup, new InMemoryWorkflowRunStore(slice.Clock), new PassScrubber(), new BoardAskingCards(_views.Views, new InMemorySessionSnapshot()), slice.Clock, _views.Views);
        using var entered = slice.Callers.Enter(A.Caller().Human().Build());
        var result = await new GetNeedsYouService(_views.Views, _views.Progress, slice.Callers, live, SliceHarness.Json, slice.Held).Handle(new GetNeedsYouRequest(ifNoneMatch), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    private sealed class SeedRows(Func<IViewRows, ValueTask<Result<Unit>>> write) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.BoardCards, ViewNames.WorkflowRuns];

        public bool Handles(string eventType) => eventType == SeedType;

        public async ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken) => await write(target);
    }

    private sealed class OffSwitch : IMcpAutoSwitch
    {
        public bool Off => true;
    }

    private sealed class PassScrubber : ITextScrubber
    {
        public string Scrub(string text) => text;
    }
}
