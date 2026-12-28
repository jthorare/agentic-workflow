using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/{board}/agents as shipped (issue 7014): it lists for a board that is there and refuses any other.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardAgentsRouteTests
{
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
}
