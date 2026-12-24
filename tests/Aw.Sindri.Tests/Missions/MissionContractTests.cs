using System.Net;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Missions;

/// <summary>The mission contract as it stands (W26): approve, resume and cancel are the owner's, and no route reads or changes a mission yet.</summary>
public sealed class MissionContractTests
{
    private const string Mission = "/sindri/missions/msn_00000000000000000000000001";
    private const string Version = """{"version":1}""";

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Every_route_refuses_and_a_session_may_not_approve_resume_or_cancel()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var token = host.Token.Value;
        HttpRequestMessage[] OwnersOnly() => [Post(Mission + "/approve", Version, Human(token)), Post(Mission + "/resume", Version, Human(token)), Post(Mission + "/cancel", Version, Human(token))];
        HttpRequestMessage[] ForAll() =>
        [
            Get("/sindri/missions", Human(token)),
            Get(Mission, Human(token)),
            Put(Mission + "/merge", """{"version":1,"merge":"auto","wave":2}""", Human(token)),
            Post(Mission + "/pause", Version, Human(token)),
            Post(Mission + "/retry", """{"version":1,"stage":"S3"}""", Human(token)),
        ];

        foreach (var request in OwnersOnly().Concat(ForAll()))
        {
            var answer = await host.Http.Ask(request);
            Assert.Contains("SND-MISSION-020", answer.Body, StringComparison.Ordinal);
        }

        using (AsSession())
        {
            foreach (var request in OwnersOnly())
            {
                var refused = await host.Http.Ask(request);
                Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
                Assert.Contains("SND-MISSION-013", refused.Body, StringComparison.Ordinal);
            }

            foreach (var request in ForAll())
            {
                var answer = await host.Http.Ask(request);
                Assert.Contains("SND-MISSION-020", answer.Body, StringComparison.Ordinal);
            }
        }
    }
}
