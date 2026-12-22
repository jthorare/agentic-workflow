using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;
using ContextRecordKey = Aw.Context.Core.Sources.RecordKey;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// End-to-end tests for Issue #5524 Slice 1: Linear project-backed boards — creation with projectKey (and prj_ resolution),
/// idempotent sync via IContextEngine.IssueList, hands-off and PR-link preservation, scheduled service, workflow block,
/// HTTP route with session fencing, and session attribution.
/// </summary>
public sealed class BoardLinearProjectSyncTests
{
    private const string ProjectUuid = "11111111-1111-4111-8111-111111111111";
    private const string ProjectKey = "linear:project/" + ProjectUuid;
    private const string IssueA = "22222222-2222-4222-8222-222222222221";
    private const string IssueB = "22222222-2222-4222-8222-222222222222";
    private const string IssueC = "22222222-2222-4222-8222-222222222223";
    private const string IssueCanceled = "22222222-2222-4222-8222-222222222224";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Sync_pulls_issues_maps_columns_and_is_idempotent()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> currentIssues =
        [
            Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"),
            Issue(IssueB, "ENG-2", "Retry failed charges", "started"),
            Issue(IssueC, "ENG-3", "Ship webhook handler", "completed"),
            Issue(IssueCanceled, "ENG-4", "Abandoned spike", "canceled"),
        ];
        var (create, sync, _) = Wiring(h, Engine(currentIssues));

        var made = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value;
        Assert.Equal(ProjectKey, made.Board.ProjectKey);

        var allAfterCreate = await h.AllCards();
        Assert.Equal(2, allAfterCreate.Count);
        var cardA = Assert.Single(allAfterCreate, c => c.IssueKey == "ENG-1");
        var cardB = Assert.Single(allAfterCreate, c => c.IssueKey == "ENG-2");
        Assert.Equal(("Backlog", BoardCardIds.For(made.Board.Id, BoardCardIds.Linear(IssueA, "acme")!)), (cardA.Column, cardA.Id));
        Assert.Equal(("In Progress", "acme"), (cardB.Column, cardB.Source?.Workspace));

        var second = (await sync.SyncBoard(made.Board, Token)).Value;
        Assert.Equal((0, 0, 4, 4), (second.Added, second.Updated, second.Skipped, second.Total));
        Assert.Equal(2, (await h.AllCards()).Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Sync_preserves_hands_off_cards_and_existing_pr_links_on_update()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> currentIssues =
        [
            Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"),
            Issue(IssueB, "ENG-2", "Retry failed charges", "started"),
        ];
        var (create, sync, cards) = Wiring(h, Engine(currentIssues));

        var made = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value;
        var all = await h.AllCards();
        var cardA = Assert.Single(all, c => c.IssueKey == "ENG-1");
        var cardB = Assert.Single(all, c => c.IssueKey == "ENG-2");

        _ = (await cards.Link(new BoardCardLinking(cardA.Id, BoardCardLinkKind.Pr, "acme/web#77", Primary: true, From: "pr"), Token)).Value;
        _ = (await cards.SetHandsOff(new BoardCardFlagging(cardB.Id, HandsOff: true), Token)).Value;

        currentIssues.Clear();
        currentIssues.AddRange([
            Issue(IssueA, "ENG-1", "Build checkout API v2", "started"),
            Issue(IssueB, "ENG-2", "Do not overwrite hands-off", "completed"),
        ]);

        var synced = (await sync.SyncBoard(made.Board, Token)).Value;
        Assert.Equal((0, 1, 1, 2), (synced.Added, synced.Updated, synced.Skipped, synced.Total));

        var detailA = await h.Detail(cardA.Id);
        Assert.Equal(("Build checkout API v2", "In Progress", "acme/web#77"), (detailA.Card.Title, detailA.Card.Column, detailA.Card.PrimaryPr));
        Assert.Contains(detailA.Links, l => l.Reference == "acme/web#77");

        var detailB = await h.Detail(cardB.Id);
        Assert.Equal(("Retry failed charges", "In Progress", true), (detailB.Card.Title, detailB.Card.Column, detailB.Card.HandsOff));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Sync_skips_archived_cards_so_stale_linear_state_never_unarchives_them()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> currentIssues = [Issue(IssueA, "ENG-1", "Build checkout API", "started")];
        var (create, sync, cards) = Wiring(h, Engine(currentIssues));

        var made = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value;
        var card = Assert.Single(await h.AllCards());
        _ = (await cards.Move(new BoardCardMoving(card.Id, "Done", card.Version, Automated: true) { Archive = true }, Token)).Value;

        var resync = (await sync.SyncBoard(made.Board, Token)).Value;

        Assert.Equal((0, 0, 1, 1), (resync.Added, resync.Updated, resync.Skipped, resync.Total));
        var after = await h.Detail(card.Id);
        Assert.Equal(("Done", true), (after.Card.Column, after.Card.Archived));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_board_resolves_attached_prj_id_and_scheduled_service_is_quiet_without_linked_boards()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var (_, sync, _) = Wiring(h, Engine([Issue(IssueA, "ENG-10", "Attached project task", "unstarted")]));
        var scheduled = new BoardLinearSyncService(h.Boards.Views.Views, sync, h.Boards.Slice.Callers);
        var grant = h.Boards.Slice.Held.Current!;

        var quiet = (await scheduled.Run(new ScheduledRun(grant, h.Boards.Slice.Clock.GetUtcNow()), Token)).Value;
        Assert.True(quiet.Idle);

        var prjId = ProjectId.From("prj_00000000000000000000000099");
        await h.Record(EventTypes.ProjectAttached, new ProjectAttached(CommandId.From(h.Boards.Slice.Ids.NewId()), prjId, ProjectKey, Name: null, State: null, Links: [], Target: null, Notes: null, Branches: null, Items: null), "project.attached:" + prjId.Value);
        await h.Boards.CatchUp();

        var resolved = (await BoardLinearProjectSync.ResolveProjectKey(h.Boards.Views.Views, prjId.Value, Token)).Value;
        Assert.Equal(ProjectKey, resolved);

        var boardId = BoardId.From("brd_scheduled_1");
        await h.Record(EventTypes.BoardCreated, new BoardCreated(boardId, "Scheduled Board", DefaultBoard.Columns, Repo: null, ProjectKey), "board.created:" + boardId.Value);
        await h.Boards.CatchUp();

        var ran = (await scheduled.Run(new ScheduledRun(grant, h.Boards.Slice.Clock.GetUtcNow()), Token)).Value;
        Assert.False(ran.Idle);
        Assert.Contains("+1", ran.Summary, StringComparison.Ordinal);
        _ = Assert.Single(await h.AllCards(), c => c.Board == boardId && c.IssueKey == "ENG-10");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Board_create_workflow_block_passes_and_outputs_projectKey()
    {
        BoardToCreate? seen = null;
        var block = new BoardCreateBlock(new StubBoardWritePort(b =>
        {
            seen = b;
            return new BoardMade(BoardId.From("brd_wf_1"), b.Name, b.Repo, b.ProjectKey);
        }));
        var config = new JsonObject { ["name"] = "Checkout", ["projectKey"] = ProjectKey };
        var context = new BlockContext(WorkflowRunId.From("wf@1:1"), NodeId.From("n1"), config, config, static _ => null);

        var result = (await block.Execute(context, Token)).Value;

        Assert.Equal(ProjectKey, seen?.ProjectKey);
        Assert.Equal(ProjectKey, result.Outputs["projectKey"]?.GetValue<string>());
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_launched_session_syncs_a_linear_project_board_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        const string Launch = "LCH-00000000000000000000000000005524";
        List<LinearIssueRow> currentIssues = [];
        var engine = Engine(currentIssues);
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: services => services.AddSingleton<IContextEngine>(engine));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");

        var created = await host.Http.Ask(Post("/sindri/boards", $$"""{"name":"Session Sync Board","projectKey":"{{ProjectKey}}"}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, created.Status);
        var boardId = JsonDocument.Parse(created.Body).RootElement.GetProperty("board").GetProperty("id").GetString();
        await ViewScenarios.CatchUp(host, ct);

        currentIssues.Add(Issue(IssueA, "ENG-42", "Sync via HTTP", "started"));
        var headBefore = (await host.App.Services.GetRequiredService<ILedgerStore>().Head(ct)).Value;

        (string Name, string Value)[] sessionHeaders = [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, Launch)];
        var synced = await host.Http.Ask(Post($"/sindri/boards/{boardId}/sync-linear", "{}", sessionHeaders));
        Assert.Equal(HttpStatusCode.OK, synced.Status);
        var body = JsonDocument.Parse(synced.Body).RootElement;
        Assert.Equal(1, body.GetProperty("added").GetInt32());
        Assert.StartsWith("""<untrusted source="sindri:board">""", body.GetProperty("projectKey").GetString(), StringComparison.Ordinal);

        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(headBefore, 100, ct)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardAdded, StringComparison.Ordinal))
            .ToList();
        var addedEvent = Assert.Single(events);
        Assert.Equal("session:launch:" + Launch, addedEvent.Envelope.Actor);
    }

    private static (CreateBoardService Create, BoardLinearProjectSync Sync, BoardCards Cards) Wiring(BoardCardsHarness h, FakeContextEngine engine)
    {
        var cards = h.Cards();
        var repos = new BoardRepos(h.Boards.Slice.Profiles, h.Boards.Tree, h.Boards.Slice.Clock, h.Boards.Seen);
        var writer = new BoardWriter(h.Boards.Slice.Store, h.Boards.Slice.Held, h.Boards.Slice.Events);
        var cardWriter = new BoardLinearCardWriter(cards, h.Gate());
        var assigned = new BoardLinearAssignedSync(h.Boards.Views.Views, h.Boards.Slice.Profiles, cardWriter, writer, h.Progress(), h.Boards.Slice.Store);
        var sync = new BoardLinearProjectSync(h.Boards.Views.Views, new BoardLinearIssueSource(h.Boards.Slice.Profiles, engine, h.Boards.Slice.Callers), cardWriter, assigned);
        var create = new CreateBoardService(h.Boards.Views.Views, repos, writer, new PassThroughScrubber(), h.Boards.Slice.Callers, h.Boards.Slice.Ids, sync);
        return (create, sync, cards);
    }

    private static LinearIssueRow Issue(string uuid, string identifier, string title, string stateType) => new(
        ContextRecordKey.From("linear:issue/" + uuid),
        title,
        $"https://linear.app/acme/issue/{identifier}",
        stateType,
        Author: "Sam",
        CreatedAt: KnownInstants.Epoch,
        ClosedAt: null,
        TeamKey: "ENG",
        new LinearIssueFields(
            ExternalId.From("team-1"),
            identifier,
            ExternalId.From("st-" + stateType),
            stateType,
            AssigneeId: null,
            Priority: 2,
            Estimate: null,
            CycleId: null,
            ExternalId.From(ProjectUuid),
            ParentId: null,
            LabelIds: [],
            DueDate: null,
            SortOrder: 1.0,
            KnownInstants.Epoch));

    private static FakeContextEngine Engine(List<LinearIssueRow> issues) => FakeContextEngine.WithLinearIssues(
        (filter, _) => Results.Success(new LinearIssuePage([.. issues.Where(i => filter.Project is null || i.Fields.ProjectId == filter.Project)], Next: null)),
        workspace: "acme");

    private sealed class StubBoardWritePort(Func<BoardToCreate, BoardMade> create) : IBoardWritePort
    {
        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(create(board)));

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
