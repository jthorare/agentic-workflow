using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Real-host HTTP coverage for the board card endpoints (issue 5247, boards spec REQ-9, agent parity Ph3d): launched sessions have full write parity across all five card writes with
/// session:launch:* ledger attribution while unknown launches fail 403 SND-AUTH-003 and no-caller service calls fail SND-AUTH-002; the owner's writes map 200/409/404;
/// GET /sindri/board-cards/{card} fences every free-text field for a session and for the owner with ?fence=1; and launched-session workflow run/rerun calls enforce LedgerGraphLaunchRuns and hands-off gate.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class BoardCardHttpHostTests
{
    private const string Fence = """<untrusted source="sindri:board">""";
    private const string Issue = "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c";

    [Fact(Timeout = 60_000)]
    public async Task Card_writes_allow_a_launched_session_with_session_attribution_and_refuse_unknown_launch()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var board = await CreateBoard(host, "Sprint");
        var card = await CreateCard(host, new UpsertBoardCardRequest(board, "Login times out", LocalKey: "login"));
        var launch = await WrapSessionScenarios.StartLaunch(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var headBefore = (await host.App.Services.GetRequiredService<ILedgerStore>().Head(ct)).Value;

        var forged = await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Forged","localKey":"forged"}""",
            (SindriHeaders.Caller, "session"), (SindriHeaders.Launch, "LCH-0000000000000000000000000000dead")));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-003"), (forged.Status, forged.Code));

        using var launched = AsLaunchedSession(launch.Value);
        var mkBoard = await host.Http.Ask(Post("/sindri/boards", """{"name":"Agent Board"}""", JobHost.Human(host)));
        var add = await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Agent card","localKey":"agent-1"}""", JobHost.Human(host)));
        var link = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"run","reference":"r1"}""", JobHost.Human(host)));
        var reopen = await host.Http.Ask(Post("/sindri/board-cards/reopen", $$"""{"card":"{{card}}","reason":"Follow-up"}""", JobHost.Human(host)));
        var handsOff = await host.Http.Ask(Post("/sindri/board-cards/hands-off", $$"""{"card":"{{card}}","on":true}""", JobHost.Human(host)));
        var move = await host.Http.Ask(Post("/sindri/board-cards/move", $$"""{"card":"{{card}}","column":"Done"}""", JobHost.Human(host)));

        Assert.All([mkBoard, add, link, reopen, handsOff, move], static r => Assert.Equal(HttpStatusCode.OK, r.Status));
        Assert.Contains(Fence + "Agent Board</untrusted>", JsonDocument.Parse(mkBoard.Body).RootElement.GetProperty("board").GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.All([add, link, reopen, handsOff, move], static r =>
            Assert.StartsWith(Fence, JsonDocument.Parse(r.Body).RootElement.GetProperty("card").GetProperty("title").GetString(), StringComparison.Ordinal));
        Assert.Equal(Fence + "Follow-up</untrusted>", JsonDocument.Parse(reopen.Body).RootElement.GetProperty("card").GetProperty("reopened").GetProperty("reason").GetString());

        var appended = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(headBefore, 100, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(6, appended.Count);
        Assert.All(appended, e => Assert.Equal("session:launch:" + launch.Value, e.Envelope.Actor));
    }

    [Fact(Timeout = 60_000)]
    public async Task Owner_writes_round_trip_and_return_409_on_stale_version_or_link_conflict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        var board = await CreateBoard(host, "Delivery");
        var cardA = await CreateCard(host, new UpsertBoardCardRequest(board, "Fix login", LinearIssue: Issue, IssueKey: "AW-12", Workspace: "acme"));
        var cardB = await CreateCard(host, new UpsertBoardCardRequest(board, "Other work", LocalKey: "other"));

        var linked = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardA}}","kind":"pr","reference":"acme/app#42","primary":true,"from":"run:r1","version":1}""", human));
        var staleLink = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardA}}","kind":"pr","reference":"acme/app#43","primary":true,"version":1}""", human));
        var heldLink = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardB}}","kind":"pr","reference":"acme/app#42","from":"run:other"}""", human));
        var staleReopen = await host.Http.Ask(Post("/sindri/board-cards/reopen", $$"""{"card":"{{cardA}}","reason":"QA regression","version":1}""", human));
        var reopened = await host.Http.Ask(Post("/sindri/board-cards/reopen", $$"""{"card":"{{cardA}}","reason":"QA regression","revertPr":"acme/app#49","version":2}""", human));
        var missing = await host.Http.Ask(Get("/sindri/board-cards/crd_none", human));
        var badWorkspace = await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Bad ws","linearIssue":"{{Issue}}","workspace":"acme\nspoof"}""", human));

        Assert.Equal(HttpStatusCode.OK, linked.Status);
        Assert.Equal((HttpStatusCode.Conflict, "SND-CARD-409"), (staleLink.Status, staleLink.Code));
        Assert.Equal((HttpStatusCode.Conflict, "SND-CARD-001"), (heldLink.Status, heldLink.Code));
        Assert.Equal((HttpStatusCode.Conflict, "SND-CARD-409"), (staleReopen.Status, staleReopen.Code));
        Assert.Equal(HttpStatusCode.OK, reopened.Status);
        Assert.Equal((HttpStatusCode.NotFound, "SND-CARD-404"), (missing.Status, missing.Code));
        Assert.Equal((HttpStatusCode.BadRequest, SindriErrors.InvalidInput.Code), (badWorkspace.Status, badWorkspace.Code));
        Assert.Contains("workspace", badWorkspace.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 60_000)]
    public async Task Get_board_card_fences_all_free_text_for_session_and_for_owner_with_fence_1_and_refuses_no_caller()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        var (board, cardA) = await SeedRichCard(host, human, ct);

        var plain = await host.Http.Ask(Get($"/sindri/board-cards/{cardA}", human));
        var piped = await host.Http.Ask(Get($"/sindri/board-cards/{cardA}?fence=1", human));
        var session = await host.Http.Ask(Get($"/sindri/board-cards/{cardA}", ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (plain.Status, piped.Status, session.Status));
        Assert.Equal(piped.Body, session.Body);
        using var plainDoc = JsonDocument.Parse(plain.Body);
        Assert.Equal("Fix login", plainDoc.RootElement.GetProperty("card").GetProperty("title").GetString());
        using var fencedDoc = JsonDocument.Parse(session.Body);
        AssertAllCardFieldsFenced(fencedDoc.RootElement, cardA);

        var boardPlain = await host.Http.Ask(Get($"/sindri/boards/{board}", human));
        var boardPiped = await host.Http.Ask(Get($"/sindri/boards/{board}?fence=1", human));
        var boardSession = await host.Http.Ask(Get($"/sindri/boards/{board}", ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (boardPlain.Status, boardPiped.Status, boardSession.Status));
        Assert.Equal(boardPiped.Body, boardSession.Body);
        AssertBoardCardFenced(boardPlain.Body, boardSession.Body, cardA);

        await using var scope = host.App.Services.CreateAsyncScope();
        var noCaller = await scope.ServiceProvider.GetRequiredService<IService<GetBoardCardRequest, GetBoardCardResponse>>().Handle(new GetBoardCardRequest(cardA), ct);
        Assert.True(noCaller.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, noCaller.Error.Code);
    }

    // the desktop and phone chat read this field. On a card where no agent works it must say that nothing takes text, never 'wake' (issue 6030)
    [Fact(Timeout = 60_000)]
    public async Task Get_board_card_holds_the_agent_field_and_its_refusal_is_fenced_for_a_session()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var board = await CreateBoard(host, "Seat");
        var card = await CreateCard(host, new UpsertBoardCardRequest(board, "Fix login", LocalKey: "seat"));
        var off = await host.Http.Ask(Post("/sindri/board-cards/hands-off", $$"""{"card":"{{card}}","on":true}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, off.Status);
        await ViewScenarios.CatchUp(host, ct);

        var plain = await host.Http.Ask(Get($"/sindri/board-cards/{card}", JobHost.Human(host)));
        var session = await host.Http.Ask(Get($"/sindri/board-cards/{card}", ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (plain.Status, session.Status));
        using var plainDoc = JsonDocument.Parse(plain.Body);
        Assert.True(plainDoc.RootElement.TryGetProperty("agent", out var agent), "the card read holds no 'agent'");
        Assert.Equal(("none", "none", "none", 0), (agent.GetProperty("route").GetString(), agent.GetProperty("occupant").GetString(), agent.GetProperty("state").GetString(), agent.GetProperty("generation").GetInt64()));
        Assert.Equal(SindriErrors.CardHandsOff.Code, agent.GetProperty("refusal").GetProperty("code").GetString());
        Assert.Equal(0, agent.GetProperty("waiting").GetArrayLength());
        using var fencedDoc = JsonDocument.Parse(session.Body);
        AssertFenced(fencedDoc.RootElement.GetProperty("agent").GetProperty("refusal").GetProperty("detail").GetString());
    }

    [Fact(Timeout = 60_000)]
    public async Task Launched_session_runs_enforce_ledger_launch_attribution_and_hands_off_gate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        var board = await CreateBoard(host, "Gate");
        var card = await CreateCard(host, new UpsertBoardCardRequest(board, "Stop automation", LocalKey: "stop"));
        var handsOff = await host.Http.Ask(Post("/sindri/board-cards/hands-off", $$"""{"card":"{{card}}","on":true}""", human));
        var moved = await host.Http.Ask(Post("/sindri/board-cards/move", $$"""{"card":"{{card}}","column":"In Progress"}""", human));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (handsOff.Status, moved.Status));

        var fixture = await SeedLaunchAttribution(host, card, ct);
        var rerunPath = $"/sindri/workflow-runs/{Uri.EscapeDataString(fixture.Ended.Value)}/rerun";

        using (AsLaunchedSession(fixture.Unrecorded.Value))
        {
            var runUnknown = await host.Http.Ask(Post($"/sindri/workflows/{fixture.Child.Value}/runs", "{}", JobHost.Human(host)));
            var rerunUnknown = await host.Http.Ask(Post(rerunPath, """{"fromNode":"start"}""", JobHost.Human(host)));
            Assert.Equal((HttpStatusCode.NotFound, SindriErrors.LaunchNotFound.Code), (runUnknown.Status, runUnknown.Code));
            Assert.Equal((HttpStatusCode.NotFound, SindriErrors.LaunchNotFound.Code), (rerunUnknown.Status, rerunUnknown.Code));
        }

        using (AsLaunchedSession(fixture.Recorded.Value))
        {
            var loop = await host.Http.Ask(Post($"/sindri/workflows/{fixture.Parent.Value}/runs", "{}", JobHost.Human(host)));
            var childBlocked = await host.Http.Ask(Post($"/sindri/workflows/{fixture.Child.Value}/runs", "{}", JobHost.Human(host)));
            var rerunBlocked = await host.Http.Ask(Post(rerunPath, """{"fromNode":"start"}""", JobHost.Human(host)));
            Assert.Equal((HttpStatusCode.Conflict, SindriErrors.GraphRunLoop.Code), (loop.Status, loop.Code));
            Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.CardHandsOff.Code), (childBlocked.Status, childBlocked.Code));
            Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.CardHandsOff.Code), (rerunBlocked.Status, rerunBlocked.Code));
        }

        Assert.Empty((await host.App.Services.GetRequiredService<IWorkflowRunStore>().InFlight(fixture.ChildId, ct)).Value);
    }

    private static async Task<LaunchFixture> SeedLaunchAttribution(GoldenHost host, string card, CancellationToken ct)
    {
        var parentId = WorkflowId.From("WF-00000000000000000000000000000001");
        var parentSlug = WorkflowSlug.From("parent-flow");
        var childId = WorkflowId.From("WF-00000000000000000000000000000002");
        var childSlug = WorkflowSlug.From("child-flow");
        await CreateActiveWorkflow(host, parentId, parentSlug, ct);
        await CreateActiveWorkflow(host, childId, childSlug, ct);

        var parentRun = WorkflowRunId.Of(parentSlug, 1, 1);
        var endedRun = WorkflowRunId.Of(childSlug, 1, 1);
        var runs = host.App.Services.GetRequiredService<IWorkflowRunStore>();
        var parentTrigger = $$"""{"kind":"manual","payload":{"cardId":"{{card}}"},"by":"owner"}""";
        _ = (await runs.Insert(new WorkflowRun(parentRun, parentId, 1, parentTrigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, host.Now(), EndedAt: null), ct)).Value;
        _ = (await runs.Insert(new WorkflowRun(endedRun, childId, 1, """{"kind":"manual","payload":null,"by":"owner"}""", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, host.Now(), host.Now()), ct)).Value;

        var recorded = A.FirstLaunchId;
        var unrecorded = LaunchId.From("LCH-00000000000000000000000000000002");
        var secrets = new LauncherOptions(host.Home).SecretsDirectory;
        LaunchSecrets.Write(secrets, recorded, WrapSessionScenarios.Proof);
        LaunchSecrets.Write(secrets, unrecorded, WrapSessionScenarios.Proof);
        var started = new LaunchStarted(recorded, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), SessionId: null, "sindri",
            LaunchScenarios.ViewerOf("none", "none", ViewerOutcomeKind.Skipped), ["tmux"], CatalogSource.Builtin, "sha256:abc")
        {
            Run = parentRun.Value,
            Node = "agent",
        };
        await ViewScenarios.Append(host, EventTypes.LaunchStarted, started, $"launch.outcome:{recorded.Value}", ct);
        await ViewScenarios.CatchUp(host, ct);
        return new LaunchFixture(parentSlug, childId, childSlug, endedRun, recorded, unrecorded);
    }

    private static async Task CreateActiveWorkflow(GoldenHost host, WorkflowId id, WorkflowSlug slug, CancellationToken ct)
    {
        var spec = new GraphSpec(Version: 1, Name: slug.Value, Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        _ = (await workflows.Create(id, slug, spec, "owner", ct)).Value;
        _ = (await workflows.Activate(id, 1, ct)).Value;
    }

    private static void AssertBoardCardFenced(string plainBody, string fencedBody, string cardId)
    {
        using var plainDoc = JsonDocument.Parse(plainBody);
        var plainCard = plainDoc.RootElement.GetProperty("board").GetProperty("cards").EnumerateArray()
            .First(c => string.Equals(c.GetProperty("card").GetProperty("id").GetString(), cardId, StringComparison.Ordinal)).GetProperty("card");
        Assert.Equal(("Fix login", "AW-12"), (plainCard.GetProperty("title").GetString(), plainCard.GetProperty("issueKey").GetString()));
        using var fencedDoc = JsonDocument.Parse(fencedBody);
        var fencedCard = fencedDoc.RootElement.GetProperty("board").GetProperty("cards").EnumerateArray()
            .First(c => string.Equals(c.GetProperty("card").GetProperty("id").GetString(), cardId, StringComparison.Ordinal)).GetProperty("card");
        AssertFenced(fencedCard.GetProperty("title").GetString());
        AssertFenced(fencedCard.GetProperty("issueKey").GetString());
        AssertFenced(fencedCard.GetProperty("reopened").GetProperty("reason").GetString());
        AssertFenced(fencedCard.GetProperty("source").GetProperty("workspace").GetString());
        AssertFenced(fencedCard.GetProperty("conflicts")[0].GetProperty("target").GetString());
        AssertFenced(fencedCard.GetProperty("conflicts")[0].GetProperty("from").GetString());
    }

    private static async Task<(string Board, string Card)> SeedRichCard(GoldenHost host, (string Name, string Value)[] human, CancellationToken ct)
    {
        var board = await CreateBoard(host, "Fencing");
        var cardA = await CreateCard(host, new UpsertBoardCardRequest(board, "Fix login", LinearIssue: Issue, IssueKey: "AW-12", Workspace: "acme-ws"));
        var cardB = await CreateCard(host, new UpsertBoardCardRequest(board, "Holder", LocalKey: "holder"));
        Assert.Equal(HttpStatusCode.OK, (await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardB}}","kind":"evidence","reference":"docs/proof.md","from":"run:other"}""", human))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardA}}","kind":"evidence","reference":"docs/proof.md","from":"run:conflict"}""", human))).Status);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{cardA}}","kind":"pr","reference":"acme/app#42","primary":true,"from":"run:fix"}""", human))).Status);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.Ask(Post("/sindri/board-cards/reopen", $$"""{"card":"{{cardA}}","reason":"Reverted in prod","revertPr":"acme/app#49"}""", human))).Status);
        await ViewScenarios.CatchUp(host, ct);
        return (board, cardA);
    }

    private static void AssertAllCardFieldsFenced(JsonElement root, string cardId)
    {
        var card = root.GetProperty("card");
        Assert.Equal(cardId, card.GetProperty("id").GetString());
        AssertFenced(card.GetProperty("title").GetString());
        AssertFenced(card.GetProperty("issueKey").GetString());
        AssertFenced(card.GetProperty("primaryPr").GetString());
        AssertFenced(card.GetProperty("reopened").GetProperty("reason").GetString());
        AssertFenced(card.GetProperty("reopened").GetProperty("revertPr").GetString());
        AssertFenced(card.GetProperty("source").GetProperty("workspace").GetString());
        AssertFenced(card.GetProperty("conflicts")[0].GetProperty("target").GetString());
        AssertFenced(card.GetProperty("conflicts")[0].GetProperty("from").GetString());
        var link = root.GetProperty("links")[0];
        AssertFenced(link.GetProperty("reference").GetString());
        AssertFenced(link.GetProperty("from").GetString());
        var history = root.GetProperty("history").EnumerateArray().ToList();
        var added = history.First(static h => string.Equals(h.GetProperty("change").GetString(), "added", StringComparison.Ordinal));
        var linked = history.First(static h => string.Equals(h.GetProperty("change").GetString(), "linked", StringComparison.Ordinal));
        var reopened = history.First(static h => string.Equals(h.GetProperty("change").GetString(), "reopened", StringComparison.Ordinal));
        AssertFenced(added.GetProperty("title").GetString());
        AssertFenced(added.GetProperty("issueKey").GetString());
        AssertFenced(linked.GetProperty("target").GetString());
        AssertFenced(linked.GetProperty("from").GetString());
        AssertFenced(reopened.GetProperty("reason").GetString());
        AssertFenced(reopened.GetProperty("target").GetString());
    }

    private static async Task<string> CreateBoard(GoldenHost host, string name)
    {
        await BuiltViews.Wait(host.App.Services, TestContext.Current.CancellationToken);
        var answer = await host.Http.Ask(Post("/sindri/boards", $$"""{"name":"{{name}}"}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        await ViewScenarios.CatchUp(host, TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(answer.Body);
        return doc.RootElement.GetProperty("board").GetProperty("id").GetString()!;   // why: a created board always carries board.id
    }

    private static async Task<string> CreateCard(GoldenHost host, UpsertBoardCardRequest request)
    {
        var payload = Encoding.UTF8.GetString(AwJson.Serialize(request, SliceHarness.Json));
        var answer = await host.Http.Ask(Post("/sindri/board-cards", payload, JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        using var doc = JsonDocument.Parse(answer.Body);
        return doc.RootElement.GetProperty("card").GetProperty("id").GetString()!;   // why: a created card always carries card.id
    }

    private static void AssertFenced(string? value)
    {
        Assert.NotNull(value);
        Assert.StartsWith(Fence, value, StringComparison.Ordinal);
        Assert.EndsWith("</untrusted>", value, StringComparison.Ordinal);
    }

    private sealed record LaunchFixture(WorkflowSlug Parent, WorkflowId ChildId, WorkflowSlug Child, WorkflowRunId Ended, LaunchId Recorded, LaunchId Unrecorded);
}
