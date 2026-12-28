using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Full agent parity on board and card HTTP writes (Ph3d, #5524): a launched agent session creates a board, exercises the /sindri/board-cards* routes,
/// and configures stage workflow bindings and board auto-move settings without the human token, and every appended board event carries 'session:launch:&lt;launchId&gt;' as its actor.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BoardCardAttributionTests
{
    private const string Launch = "LCH-0000000000000000000000000000bd01";

    private static (string Name, string Value)[] SessionHeaders =>
        [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, Launch)];

    private static readonly string[] _expectedTypes =
    [
        EventTypes.BoardCreated, EventTypes.BoardCardAdded, EventTypes.BoardCardLinked,
        EventTypes.BoardCardMoved, EventTypes.BoardCardFlagsSet, EventTypes.BoardCardReopened, EventTypes.BoardCardDetailsSet,
    ];

    private static readonly string[] _expectedBindingTypes =
    [
        EventTypes.BoardCreated, EventTypes.BoardBindingSaved, EventTypes.BoardBindingStateSet, EventTypes.BoardSettingsUpdated,
    ];

    private static async Task<string> PostAndCatchUp(GoldenHost host, string route, string body, CancellationToken ct)
    {
        var answer = await host.Http.Ask(Post(route, body, SessionHeaders));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        await ViewScenarios.CatchUp(host, ct);
        return answer.Body;
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_launched_session_writes_every_board_card_route_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await BuiltViews.Wait(host.App.Services, ct);

        var boardJson = await PostAndCatchUp(host, "/sindri/boards", """{"name":"Agent Parity Board"}""", ct);
        var boardId = JsonDocument.Parse(boardJson).RootElement.GetProperty("board").GetProperty("id").GetString();
        var cardJson = await PostAndCatchUp(host, "/sindri/board-cards", $$"""{"board":"{{boardId}}","title":"Track rollout","localKey":"rollout-1"}""", ct);
        var cardId = JsonDocument.Parse(cardJson).RootElement.GetProperty("card").GetProperty("id").GetString();

        _ = await PostAndCatchUp(host, "/sindri/board-cards/link", $$"""{"card":"{{cardId}}","kind":"pr","reference":"acme/web#42","primary":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/move", $$"""{"card":"{{cardId}}","column":"In Progress"}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/details", $$"""{"card":"{{cardId}}","notes":"scoped"}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/hands-off", $$"""{"card":"{{cardId}}","on":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/many", $$"""{"board":"{{boardId}}","key":"plan-1","cards":[{"title":"One","notes":"first"}]}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/reopen", $$"""{"card":"{{cardId}}","reason":"Found regression"}""", ct);

        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.All(_expectedTypes, type => Assert.Contains(events, e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal)));
        Assert.All(events, static e => Assert.Equal("session:launch:" + Launch, e.Envelope.Actor));
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_launched_session_reports_its_columns_skill_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var services = host.App.Services;
        LaunchSecrets.Write(services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await BuiltViews.Wait(services, ct);
        var boardId = JsonDocument.Parse(await PostAndCatchUp(host, "/sindri/boards", """{"name":"Skill Board"}""", ct)).RootElement.GetProperty("board").GetProperty("id").GetString();
        var cardJson = await PostAndCatchUp(host, "/sindri/board-cards", $$"""{"board":"{{boardId}}","title":"Fix crash","localKey":"crash-1"}""", ct);
        var card = BoardCardId.From(JsonDocument.Parse(cardJson).RootElement.GetProperty("card").GetProperty("id").GetString()!);

        // the column's line, as delivered to the launch, and what the dispatcher writes with it
        var detail = (await services.GetRequiredService<IBoardCards>().Get(card, ct)).Value!;
        var entry = (await services.GetRequiredService<ICardColumnEntry>().Current(detail, ct)).Value.Entry;
        const string request = "3f2b8a10-5c1e-4d7a-9b61-0a4c2e8f9d11";
        var wakes = services.GetRequiredService<ICardWakes>();
        _ = (await wakes.Add(new NewCardWake(card, request, "hash", "/rootCause", "column") { Actor = "service:columns", Launch = Launch }, ct)).Value;
        _ = (await wakes.Next(card, request, ct)).Value;
        _ = (await wakes.Settle(request, proven: true, ct)).Value;
        var started = new BoardColumnStarted(card, entry, [new BoardColumnSkill("rootCause"), new BoardColumnSkill("review")], request);
        _ = (await services.GetRequiredService<ILedgerStore>().Append(services.GetRequiredService<EventFactory>().Entry(EventTypes.BoardColumnStarted, started, "board.column.started:test"), services.GetRequiredService<HeldLease>().Current!, ct)).Value;
        await ViewScenarios.CatchUp(host, ct);

        _ = await PostAndCatchUp(host, "/sindri/board-cards/finish-skill", """{"skill":"rootCause","outcome":"done"}""", ct);

        var reported = Assert.Single((await services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value,
            static e => string.Equals(e.Envelope.Type, EventTypes.BoardColumnReported, StringComparison.Ordinal));
        Assert.Equal("session:launch:" + Launch, reported.Envelope.Actor);
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_launched_session_writes_board_bindings_and_settings_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await BuiltViews.Wait(host.App.Services, ct);

        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        var wfId = WorkflowId.From("WF-0000000000000000000000000000bd55");
        var spec = new GraphSpec(Version: 1, Name: "bug-to-pr", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await workflows.Create(wfId, WorkflowSlug.From("bug-to-pr"), spec, "owner", ct)).Value;
        _ = (await workflows.Activate(wfId, 1, ct)).Value;

        var boardJson = await PostAndCatchUp(host, "/sindri/boards", """{"name":"Workflow Board"}""", ct);
        var boardId = JsonDocument.Parse(boardJson).RootElement.GetProperty("board").GetProperty("id").GetString();
        var bindingJson = await PostAndCatchUp(host, $"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"In Review"}""", ct);
        var bindingId = JsonDocument.Parse(bindingJson).RootElement.GetProperty("binding").GetProperty("id").GetString();
        _ = await PostAndCatchUp(host, $"/sindri/boards/{boardId}/bindings/{bindingId}/state", """{"paused":true,"disabled":false}""", ct);
        _ = await PostAndCatchUp(host, $"/sindri/boards/{boardId}/settings", """{"autoMove":true}""", ct);

        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.All(_expectedBindingTypes, type => Assert.Contains(events, e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal)));
        Assert.All(events, static e => Assert.Equal("session:launch:" + Launch, e.Envelope.Actor));
    }
}
