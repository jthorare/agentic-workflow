using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/{board}/agents as shipped (issues 7014 and 7468): it lists for a board that is there and refuses any other.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardAgentsRouteTests
{
    private const string CodexProfile = GoldenHost.ProfileYaml + "repos:\n  - name: app\n    path: /work/app\nworkflow:\n  agent:\n    target: codex\n";

    [Fact(Timeout = 120_000)]
    public async Task The_shipped_route_lists_the_agents_of_a_board_and_refuses_one_that_is_not_there()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await BoardAgentsScenarios.Start(ct);

        var listed = await BoardAgentsScenarios.Answer(host, ct);
        var unknown = await host.Http.Ask(Get("/sindri/boards/brd-other/agents", ItemScenarios.Human(host)));
        var invalid = await host.Http.Ask(Get("/sindri/boards/%20/agents", ItemScenarios.Human(host)));

        Assert.Contains("\"claude-code\"", listed, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
        Assert.Contains("SND-BOARD-404", unknown.Body, StringComparison.Ordinal);
        Assert.Contains("SND-CLI-003", invalid.Body, StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task Shipped_board_agent_and_wake_routes_honor_workflow_agent_target_and_fail_closed_on_invalid_profile()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, profileYaml: CodexProfile, extra: static services =>
            services.Replace(ServiceDescriptor.Singleton<IStartChecks>(new FakeStartChecks())));
        var (board, first, second) = await Seed(host, ct);
        var human = ItemScenarios.Human(host);

        var agentsOk = await host.Http.Ask(Get($"/sindri/boards/{board.Value}/agents", human));
        var seatOk = await host.Http.Ask(Get($"/sindri/boards/cards/{first.Value}/agent", human));
        var wakeOk = await host.Http.Ask(Post("/sindri/agents/wake", $$"""{"requestId":"11111111-1111-4111-8111-111111111111","card":"{{first.Value}}","source":"owner"}""", human));
        Assert.Equal((HttpStatusCode.OK, "codex"), (agentsOk.Status, Picked(agentsOk.Body, "agents")));
        Assert.Equal((HttpStatusCode.OK, "codex"), (seatOk.Status, Picked(seatOk.Body, "choices")));
        Assert.Equal(HttpStatusCode.OK, wakeOk.Status);
        using (var woke = JsonDocument.Parse(wakeOk.Body))
        {
            Assert.Equal("started", woke.RootElement.GetProperty("outcome").GetString());
            Assert.StartsWith("codex/snd-", woke.RootElement.GetProperty("session").GetString(), StringComparison.Ordinal);
        }

        await ViewScenarios.CatchUp(host, ct);
        await File.WriteAllTextAsync(Path.Combine(host.Home, "profile", "profile.yaml"), "schemaVersion: [\n", ct);

        var agentsBad = await host.Http.Ask(Get($"/sindri/boards/{board.Value}/agents", human));
        var seatBad = await host.Http.Ask(Get($"/sindri/boards/cards/{second.Value}/agent", human));
        var wakeBad = await host.Http.Ask(Post("/sindri/agents/wake", $$"""{"requestId":"22222222-2222-4222-8222-222222222222","card":"{{second.Value}}","source":"owner"}""", human));
        Assert.Equal((HttpStatusCode.OK, "claude-code"), (agentsBad.Status, Picked(agentsBad.Body, "agents")));
        Assert.Equal((HttpStatusCode.OK, "claude-code"), (seatBad.Status, Picked(seatBad.Body, "choices")));
        Assert.NotEqual(HttpStatusCode.OK, wakeBad.Status);
        Assert.Contains("SND-PROFILE-002", wakeBad.Body, StringComparison.Ordinal);
    }

    private static async Task<(BoardId Board, BoardCardId First, BoardCardId Second)> Seed(GoldenHost host, CancellationToken ct)
    {
        var board = BoardId.From("brd-target");
        var first = BoardCardId.From("crd-target-1");
        var second = BoardCardId.From("crd-target-2");
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(board, "Target", DefaultBoard.Columns, Repo: "app"), "board.created:" + board.Value, ct);
        await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(first, board, DefaultBoard.Columns[0], "Start with codex", IssueKey: null, PrimaryPr: null), "board.card.added:" + first.Value, ct);
        await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(second, board, DefaultBoard.Columns[0], "Fail closed on broken profile", IssueKey: null, PrimaryPr: null), "board.card.added:" + second.Value, ct);
        await ViewScenarios.CatchUp(host, ct);
        return (board, first, second);
    }

    private static string Picked(string body, string property)
    {
        using var doc = JsonDocument.Parse(body);
        return Assert.Single(doc.RootElement.GetProperty(property).EnumerateArray(), static e => e.GetProperty("picked").GetBoolean()).GetProperty("id").GetString()!;
    }
}
