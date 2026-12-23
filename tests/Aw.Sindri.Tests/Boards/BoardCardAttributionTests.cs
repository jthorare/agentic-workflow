using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Full agent parity on board and card HTTP writes (Ph3d, #5524): a launched agent session creates a board, exercises all five /sindri/board-cards* routes,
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

    // why: the host's projector starts with a views rebuild, and a command sent before it ends gets SND-API-010 "views are rebuilding"
    private static async Task WaitForViewsRebuild(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.CatchUp(host, ct);
        var progress = host.App.Services.GetRequiredService<IProjectorStatus>();
        for (var attempt = 0; attempt < 800 && progress.Current.Rebuilding; attempt++)
        {
            await Task.Delay(25, ct);
        }
    }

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
        await WaitForViewsRebuild(host, ct);

        var boardJson = await PostAndCatchUp(host, "/sindri/boards", """{"name":"Agent Parity Board"}""", ct);
        var boardId = JsonDocument.Parse(boardJson).RootElement.GetProperty("board").GetProperty("id").GetString();
        var cardJson = await PostAndCatchUp(host, "/sindri/board-cards", $$"""{"board":"{{boardId}}","title":"Track rollout","localKey":"rollout-1"}""", ct);
        var cardId = JsonDocument.Parse(cardJson).RootElement.GetProperty("card").GetProperty("id").GetString();

        _ = await PostAndCatchUp(host, "/sindri/board-cards/link", $$"""{"card":"{{cardId}}","kind":"pr","reference":"acme/web#42","primary":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/move", $$"""{"card":"{{cardId}}","column":"In Progress"}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/details", $$"""{"card":"{{cardId}}","notes":"scoped"}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/hands-off", $$"""{"card":"{{cardId}}","on":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/reopen", $$"""{"card":"{{cardId}}","reason":"Found regression"}""", ct);

        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.All(_expectedTypes, type => Assert.Contains(events, e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal)));
        Assert.All(events, static e => Assert.Equal("session:launch:" + Launch, e.Envelope.Actor));
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_launched_session_writes_board_bindings_and_settings_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await WaitForViewsRebuild(host, ct);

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
