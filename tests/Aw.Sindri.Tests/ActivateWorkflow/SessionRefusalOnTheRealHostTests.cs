using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>A session reaches the same activation lookup as the owner. Pause remains owner-only.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class SessionRefusalOnTheRealHostTests
{
    [Fact(Timeout = 60_000)]
    public async Task A_session_reaches_activation_but_cannot_pause()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        using var asSession = AsSession();

        var activate = await host.Http.Ask(Post("/sindri/workflows/nope/activate", json: null, Human(host.Token.Value)));
        var pause = await host.Http.Ask(Post("/sindri/workflows/nope/pause", json: null, Human(host.Token.Value)));
        using var asHuman = AsHuman();
        var owner = await host.Http.Ask(Post("/sindri/workflows/nope/activate", json: null, Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.NotFound, "SND-GRAPH-008"), (activate.Status, activate.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (pause.Status, pause.Code));
        Assert.Equal((HttpStatusCode.NotFound, "SND-GRAPH-008"), (owner.Status, owner.Code));
    }
}
