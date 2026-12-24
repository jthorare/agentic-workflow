using System.Net;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Seam B as it stands: the permission routes are the owner's, and no route stores or merges anything yet.</summary>
public sealed class MergeContractTests
{
    private const string BoardRoute = "/sindri/boards/brd-1/merge-permission";
    private const string CardRoute = "/sindri/board-cards/merge-permission";
    private const string MergeRoute = "/sindri/board-cards/merge";
    private const string BoardBody = """{"permission":"alone"}""";
    private const string CardBody = """{"card":"crd-1","permission":"alone"}""";
    private const string MergeBody = """{"card":"crd-1","head":"0123456789abcdef0123456789abcdef01234567","requestId":"3f2b8a10-5c1e-4d7a-9b61-0a4c2e8f9d11"}""";

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_number_is_not_a_permission_or_a_gesture()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        foreach (var (route, body) in new[]
        {
            (BoardRoute, """{"permission":1}"""),
            (CardRoute, """{"card":"crd-1","permission":7}"""),
            (MergeRoute, MergeBody.Replace("}", ",\"how\":1}", StringComparison.Ordinal)),
        })
        {
            var answer = await host.Http.Ask(Post(route, body, Human(host.Token.Value)));
            Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
            Assert.Contains("SND-CLI-003", answer.Body, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_three_routes_refuse_and_a_session_may_not_change_a_permission()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        foreach (var (route, body) in new[] { (BoardRoute, BoardBody), (CardRoute, CardBody), (MergeRoute, MergeBody) })
        {
            var owner = await host.Http.Ask(Post(route, body, Human(host.Token.Value)));
            Assert.Contains("SND-BOARD-012", owner.Body, StringComparison.Ordinal);
        }

        using (AsSession())
        {
            foreach (var (route, body) in new[] { (BoardRoute, BoardBody), (CardRoute, CardBody) })
            {
                var session = await host.Http.Ask(Post(route, body, Human(host.Token.Value)));
                Assert.Equal(HttpStatusCode.Forbidden, session.Status);
                Assert.Contains("SND-AUTH-002", session.Body, StringComparison.Ordinal);
            }

            var merge = await host.Http.Ask(Post(MergeRoute, MergeBody, Human(host.Token.Value)));
            Assert.Contains("SND-BOARD-012", merge.Body, StringComparison.Ordinal);
        }
    }
}
