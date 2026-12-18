using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Real-host HTTP coverage for the board card endpoints (issue 5247): launched sessions are refused all three card writes with 403 SND-AUTH-002 and append no card events;
/// the owner's writes map 200/409/404; GET /sindri/board-cards/{card} fences every free-text field for a session and for the owner with ?fence=1; and GetBoardCardService
/// refuses when no caller context is entered.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class BoardCardHttpHostTests
{
    private const string Fence = """<untrusted source="sindri:board">""";
    private const string Issue = "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c";

    [Fact(Timeout = 60_000)]
    public async Task Card_writes_refuse_a_launched_session_with_403_SND_AUTH_002_and_append_no_card_events()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var board = await CreateBoard(host, "Sprint");
        var card = await CreateCard(host, new UpsertBoardCardRequest(board, "Login times out", LocalKey: "login"));
        var launch = await WrapSessionScenarios.StartLaunch(host, ct);
        var headBefore = (await host.App.Services.GetRequiredService<ILedgerStore>().Head(ct)).Value;

        using var launched = AsLaunchedSession(launch.Value);
        var add = await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Rogue","localKey":"rogue"}""", JobHost.Human(host)));
        var link = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"run","reference":"r1"}""", JobHost.Human(host)));
        var reopen = await host.Http.Ask(Post("/sindri/board-cards/reopen", $$"""{"card":"{{card}}","reason":"rogue"}""", JobHost.Human(host)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (add.Status, add.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (link.Status, link.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (reopen.Status, reopen.Code));
        var appended = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(headBefore, 100, ct)).Value;
        Assert.DoesNotContain(appended, static e => e.Envelope.Type.StartsWith("board.card.", StringComparison.Ordinal));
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
        AssertFenced(card.GetProperty("reopened").GetProperty("reason").GetString());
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
        var answer = await host.Http.Ask(Post("/sindri/boards", $$"""{"name":"{{name}}"}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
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
}
