using System.Net;
using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearFencing;

/// <summary>A session's live Linear reads go through Context, which keeps them the owner's, and come back fenced (#5489): the real route, service and side facts.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearSessionReadsThroughTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/sindri/linear/lookups/ENG", "team", "name", "Engineering")]
    [InlineData("/sindri/linear/since", "items", "from", "Todo")]
    public async Task A_session_reads_it_fenced_and_the_owner_plain(string route, string holder, string member, string text)
    {
        await using var host = await Start();

        Assert.Equal($"""<untrusted source="sindri:linear">{text}</untrusted>""", await Read(host, route, holder, member, ItemScenarios.Session("demo")));
        Assert.Equal(text, await Read(host, route, holder, member, ItemScenarios.Human(host)));
    }

    [Theory]
    [InlineData("/sindri/linear/lookups/ENG")]
    [InlineData("/sindri/linear/since")]
    public async Task A_caller_without_a_valid_credential_is_refused(string route)
    {
        await using var host = await Start();

        var answer = await host.Http.Ask(Get(route, Human("not-the-token")));

        Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
    }

    private static async Task<string?> Read(GoldenHost host, string route, string holder, string member, (string Name, string Value)[] caller)
    {
        var answer = await host.Http.Ask(Get(route, caller));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var document = JsonDocument.Parse(answer.Body);
        var found = document.RootElement.GetProperty(holder);
        return (found.ValueKind == JsonValueKind.Array ? found[0] : found).GetProperty(member).GetString();
    }

    private static async Task<GoldenHost> Start()
    {
        var changes = new LinearSince(
            [new LinearSinceChange(RecordKey.From("linear:issue/1"), "ENG-1", "state", Old: null, New: null, DateTimeOffset.UnixEpoch.AddDays(1), "sync", "Todo", "Done")], []);
        var engine = FakeContextEngine.WithOwnerOnlySideReads(new UserRef(ExternalId.From("00000000-0000-4000-8000-000000000001"), "Owner"), changes,
            static team => new LinearTeamLookups(ExternalId.From("00000000-0000-4000-8000-0000000000e1"), team, [], [], [], [], "Engineering", SyncedAt: null));
        var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, extra: services => services.Replace(ServiceDescriptor.Singleton<IContextEngine>(engine)));
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);
        return host;
    }
}
