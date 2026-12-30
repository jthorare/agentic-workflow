using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.GetNeedsYou;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>Home notices for card workflow runs show the card's title, lead with the agent's summary, open active shown cards, and keep their old text when the card is gone (issue 7235).</summary>
[Lane(TestLane.Unit)]
public sealed class CardNoticeRowsTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private static readonly BoardId _boardId = BoardId.From("brd_0123456789abcdef0123456789abcdef");
    private static readonly BoardCardId _cardId = BoardCardId.From("crd_9db1a2b3c4d5e6f70123456789abcdef");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("board-plan-build@1:4");
    private readonly ViewsHarness _views = new();
    private long _sequence = 100;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardRow Board(bool archived = false, BoardAssignee? assignee = null, IReadOnlyList<string>? members = null, DateTimeOffset? syncedAt = null) =>
        new(_boardId, "Engineering", ["Backlog", "In Progress", "Done"], "jthorare/agentic-workflow", KnownInstants.Epoch, Archived: archived, Assignee: assignee, Members: members, SyncedAt: syncedAt);

    private static BoardCardRow Card(string title = "Home notice shows title", string? issueKey = "GH-7235", bool archived = false, bool removed = false) =>
        new(_cardId, _boardId, "In Progress", title, issueKey, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch) { Archived = archived, Removed = removed };

    private static string CardTrigger(BoardCardId card) =>
        new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject { ["cardId"] = card.Value } }.ToJsonString();

    [Fact]
    public async Task A_stored_legacy_card_notice_shows_the_cards_title_leads_with_the_agents_summary_and_opens_the_card()
    {
        await SeedBoard(Board());
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build",
            $"feat/fix-7235 {Commit} \u2014 Fixed the Home notice title and added tests. / Independent review: Clean.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.StartsWith("Fixed the Home notice title and added tests.", row.Reason, StringComparison.Ordinal);
        Assert.Contains($"feat/fix-7235 {Commit}", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.Card(_boardId, _cardId), row.Open.Route);
        Assert.Equal("Open the card", row.Open.Label);
        Assert.Equal(new NeedsYouSubject(SubjectKind.WorkflowRun, SubjectId.From("board-plan-build.1:4")), row.Subject);
    }

    [Theory]
    [InlineData("idle", "Card {id} v1: nothing to do", "#7235 Home notice shows title: nothing to do")]
    [InlineData("expired", "No answer for card {id} v1 in one day. Nothing was built. Start a new plan run.", "No answer for #7235 Home notice shows title in one day. Nothing was built. Start a new plan run.")]
    public async Task Legacy_idle_and_expired_notices_replace_the_internal_id_with_the_cards_title(string node, string rawTemplate, string expected)
    {
        await SeedBoard(Board());
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, node, rawTemplate.Replace("{id}", _cardId.Value, StringComparison.Ordinal), "Nothing was built.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal(expected, row.Title);
        Assert.Equal(NeedsYouRoutes.Card(_boardId, _cardId), row.Open.Route);
    }

    [Fact]
    public async Task A_legacy_notice_finds_its_card_from_its_title_when_the_run_row_is_missing()
    {
        await SeedBoard(Board());
        await SeedCard(Card(title: "Fix login", issueKey: null));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"fix/login {Commit} \u2014 Fixed login.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("Fix login", row.Title);
        Assert.StartsWith("Fixed login.", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.Card(_boardId, _cardId), row.Open.Route);
    }

    [Fact]
    public async Task A_new_card_notice_adds_the_issue_number_and_opens_the_card()
    {
        await SeedBoard(Board());
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", "Home notice shows title", $"Fixed the notice. / feat/fix-7235 {Commit}");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.Equal($"Fixed the notice. / feat/fix-7235 {Commit}", row.Reason);
        Assert.Equal(NeedsYouRoutes.Card(_boardId, _cardId), row.Open.Route);
    }

    [Theory]
    [InlineData("tell", "Old title", "#7235 New title")]
    [InlineData("idle", "Old title: nothing to do", "#7235 New title: nothing to do")]
    [InlineData("expired", "No answer for Old title in one day. Nothing was built. Start a new plan run.", "No answer for #7235 New title in one day. Nothing was built. Start a new plan run.")]
    public async Task Renaming_a_card_updates_new_format_notices_and_keeps_the_issue_number(string node, string storedTitle, string expectedTitle)
    {
        await SeedBoard(Board());
        await SeedCard(Card(title: "Old title"));
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, node, storedTitle, "Done.");

        var first = await Query();
        await SeedCard(Card(title: "New title"));
        var second = await Query(first.Tag);

        Assert.False(second.NotModified);
        Assert.Equal(expectedTitle, Assert.Single(second.Rows).Title);
    }

    [Fact]
    public async Task Truncated_long_titles_on_expired_and_idle_notices_still_keep_the_issue_number()
    {
        var longTitle = new string('a', 110);
        await SeedBoard(Board());
        await SeedCard(Card(title: longTitle));
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "expired", $"No answer for {longTitle} in one day. Nothing was built. Start a new plan run.", "Plan summary");
        await FoldNote(_run, "idle", $"{longTitle}: nothing to do", "Draft open");

        var rows = (await Query()).Rows;

        var expired = Assert.Single(rows, static r => r.Id.Value.EndsWith(":expired", StringComparison.Ordinal));
        var idle = Assert.Single(rows, static r => r.Id.Value.EndsWith(":idle", StringComparison.Ordinal));
        Assert.StartsWith("No answer for #7235 ", expired.Title, StringComparison.Ordinal);
        Assert.StartsWith("#7235 ", idle.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_notice_keeps_its_old_text_and_run_link_when_its_card_is_gone()
    {
        var oldTitle = $"Card {_cardId.Value} v1 \u2022 board-plan-build";
        var oldBody = $"feat/fix-7235 {Commit} \u2014 Fixed the notice.";
        await SeedBoard(Board());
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
        await SeedBoard(Board());
        await SeedCard(Card(archived: true));
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"feat/fix-7235 {Commit} \u2014 Merged cleanly.");

        var row = Assert.Single((await Query()).Rows);

        Assert.Equal("#7235 Home notice shows title", row.Title);
        Assert.StartsWith("Merged cleanly.", row.Reason, StringComparison.Ordinal);
        Assert.Equal(NeedsYouRoutes.WorkflowRun(_run), row.Open.Route);
    }

    [Fact]
    public async Task A_notice_for_a_card_on_an_archived_hidden_or_missing_board_keeps_the_run_link_and_moves_the_tag()
    {
        await SeedBoard(Board(archived: false));
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"feat/fix-7235 {Commit} \u2014 Done.");

        var active = await Query();
        Assert.Equal(NeedsYouRoutes.Card(_boardId, _cardId), Assert.Single(active.Rows).Open.Route);

        // Archiving the board invalidates the ETag and falls back to the run route
        await SeedBoard(Board(archived: true));
        var archived = await Query(active.Tag);
        Assert.False(archived.NotModified);
        Assert.Equal(("#7235 Home notice shows title", NeedsYouRoutes.WorkflowRun(_run)), (Assert.Single(archived.Rows).Title, Assert.Single(archived.Rows).Open.Route));

        // Assignee-filtered board that no longer shows the card also keeps the run route
        await SeedBoard(Board(archived: false, assignee: new BoardAssignee("u-1", "Joi", "acme"), members: [], syncedAt: KnownInstants.Epoch));
        var hidden = await Query(archived.Tag);
        Assert.False(hidden.NotModified);
        Assert.Equal(NeedsYouRoutes.WorkflowRun(_run), Assert.Single(hidden.Rows).Open.Route);
    }

    [Fact]
    public async Task Non_card_and_waiting_notices_and_custom_node_titles_are_preserved()
    {
        var nightly = WorkflowRunId.From("nightly@3:12");
        await SeedBoard(Board());
        await SeedCard(Card());
        await SeedRun(_run, CardTrigger(_cardId));
        await SeedRun(nightly, """{"kind":"schedule"}""");
        await FoldNote(nightly, "tell", "Daily digest", "All green.");
        await FoldNote(_run, "qa_check", "QA failed", "3 checks failed.");
        await _views.Apply([Recorded.Of(_views.Slice.Events, EventTypes.WorkflowNotify,
            new WorkflowNotifyPayload(_run, NodeId.From("build"), "Step build of board-plan-build has waited since 12:00 for its own background command", Body: null, "service:workflow") { Waiting = true }, ++_sequence)]);

        var rows = (await Query()).Rows;

        var digest = Assert.Single(rows, static r => r.Id.Value == "workflow-notify:nightly@3:12:tell");
        Assert.Equal(("Daily digest", "All green.", NeedsYouRoutes.WorkflowRun(nightly)), (digest.Title, digest.Reason, digest.Open.Route));

        var qa = Assert.Single(rows, static r => r.Id.Value == "workflow-notify:board-plan-build@1:4:qa_check");
        Assert.Equal(("QA failed", NeedsYouRoutes.Card(_boardId, _cardId)), (qa.Title, qa.Open.Route));

        var waiting = Assert.Single(rows, static r => r.Id.Value == "workflow-waiting:board-plan-build@1:4:build");
        Assert.Equal(("Step build of board-plan-build has waited since 12:00 for its own background command", NeedsYouRoutes.WorkflowRun(_run)), (waiting.Title, waiting.Open.Route));
    }

    [Fact]
    public async Task Joining_many_notices_uses_bounded_view_reads_instead_of_one_per_notice()
    {
        await SeedBoard(Board());
        await SeedCard(Card());
        for (var i = 1; i <= 30; i++)
        {
            var run = WorkflowRunId.From(string.Create(CultureInfo.InvariantCulture, $"review-watch@1:{i}"));
            await SeedRun(run, """{"kind":"schedule"}""");
            await FoldNote(run, "tell", string.Create(CultureInfo.InvariantCulture, $"Review watch {i}"), "All green.");
        }

        await SeedRun(_run, CardTrigger(_cardId));
        await FoldNote(_run, "tell", $"Card {_cardId.Value} v1 \u2022 board-plan-build", $"feat/fix-7235 {Commit} \u2014 Done.");

        var calls = new List<string>();
        var response = await Query(reader: new CountingReader(_views.Views, calls));

        Assert.Equal(31, response.Rows.Count);
        Assert.Equal("#7235 Home notice shows title", Assert.Single(response.Rows, static r => r.Id.Value == "workflow-notify:board-plan-build@1:4:tell").Title);
        Assert.Equal(1, calls.Count(static c => c == "List:" + ViewNames.WorkflowRuns));
        Assert.Equal(0, calls.Count(static c => c == "Get:" + ViewNames.WorkflowRuns));
        Assert.Equal(0, calls.Count(static c => c == "Get:" + ViewNames.BoardCards));
    }

    private Task FoldNote(WorkflowRunId run, string node, string title, string? body) =>
        _views.Apply([Recorded.Of(_views.Slice.Events, EventTypes.WorkflowNotify, new WorkflowNotifyPayload(run, NodeId.From(node), title, body, "service:workflow"), ++_sequence)]);

    private Task SeedBoard(BoardRow board) =>
        _views.Seed([ViewNames.Boards], t => t.Put(ViewNames.Boards, board.Id.Value, board, Token));

    private Task SeedCard(BoardCardRow card) =>
        _views.Seed([ViewNames.BoardCards], t => t.Put(ViewNames.BoardCards, card.Id.Value, card, Token));

    private Task SeedRun(WorkflowRunId run, string trigger) =>
        _views.Seed([ViewNames.WorkflowRuns], t => t.Put(ViewNames.WorkflowRuns, run.Value,
            new WorkflowRunRow(run, _workflow, 1, trigger, "succeeded", Error: null, KnownInstants.Epoch, KnownInstants.Epoch.AddMinutes(1), NodeId.From("tell"), ItemId: null, _sequence), Token));

    private async Task<GetNeedsYouResponse> Query(string? ifNoneMatch = null, IViewReader? reader = null)
    {
        var slice = _views.Slice;
        if (slice.Held.Current is null)
        {
            _ = await slice.HoldLease();
        }

        var jobs = new InMemoryJobViews();
        var gate = new McpAutoGate(slice.Profiles, new McpEvents(slice.Held, slice.Store, slice.Events, slice.Callers), new OffSwitch(), jobs);
        var setup = new SetupNotices(jobs, slice.Profiles, new PassThroughScrubber(), slice.Clock, gate, new TurnOnMcpSighting());
        var live = new NeedsYouLiveRows(setup, new InMemoryWorkflowRunStore(slice.Clock), new PassThroughScrubber(), new BoardAskingCards(_views.Views, new InMemorySessionSnapshot()), slice.Clock, _views.Views);
        using var entered = slice.Callers.Enter(A.Caller().Human().Build());
        var result = await new GetNeedsYouService(reader ?? _views.Views, _views.Progress, slice.Callers, live, SliceHarness.Json, slice.Held).Handle(new GetNeedsYouRequest(ifNoneMatch), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value;
    }

    private sealed class OffSwitch : IMcpAutoSwitch
    {
        public bool Off => true;
    }

    private sealed class CountingReader(IViewReader inner, List<string> calls) : IViewReader
    {
        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class
        {
            calls.Add("Get:" + view);
            return inner.Get<TRow>(view, key, cancellationToken);
        }

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => inner.GetSnapshot<TRow>(view, key, cancellationToken);

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class
        {
            calls.Add("List:" + view);
            return inner.List<TRow>(view, cancellationToken);
        }

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => inner.Range<TRow>(view, afterKey, beforeKey, max, cancellationToken);

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => inner.RangeDescending<TRow>(view, afterKey, beforeKey, max, cancellationToken);

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => inner.Where<TRow>(view, column, value, cancellationToken);

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => inner.Mark(view, cancellationToken);

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => inner.State(cancellationToken);
    }
}
