using Aw.Sindri.Contracts.Routes;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The heartbeat of a launch that is no longer open reaches its service, and no other route opens to it (issue 6385).</summary>
[Lane(TestLane.Integration)]
public sealed class LostHeartbeatRouteTests
{
    [Fact(Timeout = 60_000)]
    public async Task Only_the_heartbeat_takes_a_launch_that_is_not_open()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml);
        const string launch = "LCH-0000000000000000000000000000dead";
        (string, string)[] headers = [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, launch), (SindriHeaders.LaunchSecret, "not-a-real-proof")];

        var beat = await host.Http.Ask(Post($"/sindri/sessions/{launch}/heartbeat", "{}", headers));
        var other = await host.Http.Ask(Post($"/sindri/launches/{launch}/revive", "{}", headers));

        Assert.DoesNotContain("doesn't name an open launch", beat.Body, StringComparison.Ordinal);
        Assert.Contains("doesn't name an open launch", other.Body, StringComparison.Ordinal);
    }
}
