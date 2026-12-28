using Aw.Kernel.Testing;
using Aw.Sindri.Tests.Jobs;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.StopSession;

/// <summary>Issue 7150: the app's "Stop…" asks a route that exists, and only a person may ask it.</summary>
[Lane(TestLane.Integration)]
public sealed class StopSessionRouteTests
{
    private const string Agent = "/sindri/sessions/claude-code/not-here";

    [Fact(Timeout = 60_000)]
    public async Task The_stop_route_answers_a_person_and_refuses_an_agent_session()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);   // its views follow the ledger, and a stop waits for them

        var person = await host.Http.Ask(Post(Agent + "/stop", json: null, Human(host.Token.Value)));
        var session = await host.Http.Ask(Post(Agent + "/stop", json: null, (SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli")));

        Assert.Contains("SND-SESSION-404", person.Body, StringComparison.Ordinal);
        Assert.Contains("SND-AUTH-002", session.Body, StringComparison.Ordinal);
    }
}
