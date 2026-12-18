using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Full agent parity on board and card HTTP writes (Ph3d): a launched agent session creates a board and exercises all five /sindri/board-cards* routes
/// without the human token, and every appended board/card event carries 'session:launch:&lt;launchId&gt;' as its actor.
/// </summary>
public sealed class BoardCardAttributionTests
{
    private const string Launch = "LCH-0000000000000000000000000000bd01";

    private static (string Name, string Value)[] SessionHeaders =>
        [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, Launch)];

    private static readonly string[] _expectedTypes =
    [
        EventTypes.BoardCreated, EventTypes.BoardCardAdded, EventTypes.BoardCardLinked,
        EventTypes.BoardCardMoved, EventTypes.BoardCardFlagsSet, EventTypes.BoardCardReopened,
    ];

    private static async Task<string> PostAndCatchUp(GoldenHost host, string route, string body, CancellationToken ct)
    {
        var answer = await host.Http.Ask(Post(route, body, SessionHeaders));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        await ViewScenarios.CatchUp(host, ct);
        return answer.Body;
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_launched_session_writes_every_board_card_route_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");

        var boardJson = await PostAndCatchUp(host, "/sindri/boards", """{"name":"Agent Parity Board"}""", ct);
        var boardId = JsonDocument.Parse(boardJson).RootElement.GetProperty("board").GetProperty("id").GetString()!;
        var cardJson = await PostAndCatchUp(host, "/sindri/board-cards", $$"""{"board":"{{boardId}}","title":"Track rollout","localKey":"rollout-1"}""", ct);
        var cardId = JsonDocument.Parse(cardJson).RootElement.GetProperty("card").GetProperty("id").GetString()!;

        _ = await PostAndCatchUp(host, "/sindri/board-cards/link", $$"""{"card":"{{cardId}}","kind":"pr","reference":"acme/web#42","primary":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/move", $$"""{"card":"{{cardId}}","column":"In Progress"}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/hands-off", $$"""{"card":"{{cardId}}","on":true}""", ct);
        _ = await PostAndCatchUp(host, "/sindri/board-cards/reopen", $$"""{"card":"{{cardId}}","reason":"Found regression"}""", ct);

        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.All(_expectedTypes, type => Assert.Contains(events, e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal)));
        Assert.All(events, static e => Assert.Equal("session:launch:" + Launch, e.Envelope.Actor));
    }
}
