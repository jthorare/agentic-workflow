using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Seam C as it stands: neither route lists or writes anything yet.</summary>
public sealed class BoardDefinitionContractTests
{
    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Both_routes_refuse_as_not_built()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        var list = await host.Http.Ask(Get("/sindri/boards/definitions", Human(host.Token.Value)));
        var apply = await host.Http.Ask(Post("/sindri/boards/brd-1/definition", """{"definition":"idea-to-shipped","settings":{"repo":"app"},"dryRun":true}""", Human(host.Token.Value)));

        Assert.Contains("SND-BOARD-012", list.Body, StringComparison.Ordinal);
        Assert.Contains("SND-BOARD-012", apply.Body, StringComparison.Ordinal);
    }
}
