using Aw.Kernel.Testing;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Infrastructure.Messages;
using Aw.Sindri.Testing.Messages;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>SlackWebClient over a stub of Slack's Web API holds to <see cref="SlackClientContract"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class SlackWebClientContractTests : SlackClientContract, IDisposable
{
    private readonly List<SlackWebClient> _made = [];

    public void Dispose()
    {
        foreach (var client in _made)
        {
            client.Dispose();
        }
    }

    protected override ISlackClient Create()
    {
        var slack = new SlackStubHandler(static request => string.Equals(request.Headers.Authorization?.Parameter, KnownToken, StringComparison.Ordinal)
            ? SlackStubHandler.Json("{\"ok\":true,\"team_id\":\"T0HARBOR\",\"user_id\":\"U0JOI\"}")
            : SlackStubHandler.Json("{\"ok\":false,\"error\":\"invalid_auth\"}"));
        var client = new SlackWebClient(slack, new SlackWebSettings(BaseUrlOverride: null, Home: "/nonexistent-sindri-home"), new SlackRateBudget(), new FakeTimeProvider(KnownInstants.Epoch));
        _made.Add(client);
        return client;
    }
}
