using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/{board} as shipped: a card whose linked agent was just asked for reads as running.</summary>
public sealed class BoardStartedAgentRouteTests
{
    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_board_route_shows_the_agent_a_card_links()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var launch = LaunchId.From("LCH-" + new string('1', 32));
        var session = "claude-code/" + LaunchSessionName.For(launch);
        var board = await Id(host, "/sindri/boards", """{"name":"Work"}""", "board", human, ct);
        var card = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Ship it"}""", "card", human, ct);
        var linked = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"session","reference":"{{session}}"}""", human));
        Assert.Equal(HttpStatusCode.OK, linked.Status);
        await Record(host, new ItemOpenRequested(launch, ItemId.From("ITM-" + new string('2', 32)), LaunchMode.Open, AgentId.From("claude-code"), "click"), ct);
        await ViewScenarios.CatchUp(host, ct);

        var read = await host.Http.Ask(Get($"/sindri/boards/{board}", human));

        Assert.Equal(HttpStatusCode.OK, read.Status);
        using var doc = JsonDocument.Parse(read.Body);
        var shown = doc.RootElement.GetProperty("board").GetProperty("cards")[0];
        Assert.Equal([session], shown.GetProperty("sessions").EnumerateArray().Select(static s => s.GetString()), StringComparer.Ordinal);
        Assert.Equal((1, "running"), (shown.GetProperty("workingSessions").GetInt32(), shown.GetProperty("status").GetProperty("word").GetString()));
    }

    private static async Task<string> Id(GoldenHost host, string path, string body, string of, (string Name, string Value)[] caller, CancellationToken ct)
    {
        var made = await host.Http.Ask(Post(path, body, caller));
        Assert.Equal(HttpStatusCode.OK, made.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var doc = JsonDocument.Parse(made.Body);
        return doc.RootElement.GetProperty(of).GetProperty("id").GetString()!;
    }

    private static async Task Record(GoldenHost host, ItemOpenRequested asked, CancellationToken ct)
    {
        var services = host.App.Services;
        var entry = services.GetRequiredService<EventFactory>().Entry(EventTypes.ItemOpenRequested, asked, "started-agent-route");
        var appended = await services.GetRequiredService<ILedgerStore>().Append(entry, services.GetRequiredService<HeldLease>().Current!, ct);
        Assert.True(appended.IsSuccess, appended.IsError ? appended.Error.ToString() : null);
    }
}
