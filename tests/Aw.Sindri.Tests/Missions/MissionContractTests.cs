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
        foreach (var request in OwnersOnly(token).Concat(ForAll(token)))
        {
            var answer = await host.Http.Ask(request);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.Status);
            Assert.Contains("SND-MISSION-020", answer.Body, StringComparison.Ordinal);
        }

        await BadMergeBodiesAreRefused(host, token);

        using (AsSession())
        {
            foreach (var request in OwnersOnly(token))
            {
                var refused = await host.Http.Ask(request);
                Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
                Assert.Contains("SND-MISSION-013", refused.Body, StringComparison.Ordinal);
            }

            foreach (var request in ForAll(token))
            {
                var answer = await host.Http.Ask(request);
                Assert.Contains("SND-MISSION-020", answer.Body, StringComparison.Ordinal);
            }
        }
    }

    private static HttpRequestMessage[] OwnersOnly(string token) =>
        [Post(Mission + "/approve", Version, Human(token)), Post(Mission + "/resume", Version, Human(token)), Post(Mission + "/cancel", Version, Human(token))];

    private static HttpRequestMessage[] ForAll(string token) =>
    [
        Get("/sindri/missions", Human(token)),
        Get(Mission, Human(token)),
        Put(Mission + "/merge", """{"version":1,"merge":"auto","wave":2}""", Human(token)),
        Post(Mission + "/pause", Version, Human(token)),
        Post(Mission + "/retry", """{"version":1,"stage":"S3"}""", Human(token)),
    ];

    // no target, both targets, a misspelt target and a number for who merges are refused before any service
    private static async Task BadMergeBodiesAreRefused(GoldenHost host, string token)
    {
        foreach (var body in (string[])["""{"version":1,"merge":"auto"}""", """{"version":1,"merge":"auto","wave":2,"stage":"S3"}""",
            """{"version":1,"merge":"auto","stge":"S3"}""", """{"version":1,"merge":1,"wave":2}""", """{"version":1,"merge":7,"wave":2}"""])
        {
            var refused = await host.Http.Ask(Put(Mission + "/merge", body, Human(token)));
            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        }
    }
}
