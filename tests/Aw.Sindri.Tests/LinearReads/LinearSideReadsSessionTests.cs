using System.Net;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>
/// A session's 'GET /linear/lookups/{team}' and 'GET /linear/since' through the real side facts and Context's real reads over the stored rows (#6145). The goldens answer from a fake that never looks at the caller, so only this shows
/// what a session gets.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LinearSideReadsSessionTests
{
    private const string Profile = ItemScenarios.ProfileYaml + "context:\n  sources:\n    linear: { teams: [ENG] }\n";
    private const string Fenced = "<untrusted source=\"sindri:linear\">";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_reads_a_teams_pickers_with_Linears_names_fenced()
    {
        await using var host = await Seeded();

        var answer = await host.Http.Ask(Get("/sindri/linear/lookups/ENG", ItemScenarios.Session("demo")));

        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var body = JsonDocument.Parse(answer.Body);
        Assert.Equal(Fenced + "Todo</untrusted>", body.RootElement.GetProperty("states")[0].GetProperty("name").GetString());
        Assert.Equal(Fenced + "Sam Lee</untrusted>", body.RootElement.GetProperty("members")[0].GetProperty("name").GetString());
        Assert.Equal(Fenced + "Engineering</untrusted>", body.RootElement.GetProperty("team").GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_session_reads_what_changed()
    {
        await using var host = await Seeded();

        var answer = await host.Http.Ask(Get("/sindri/linear/since", ItemScenarios.Session("demo")));

        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
    }

    [Fact]
    public async Task A_sessions_connection_read_has_the_team_names_fenced()
    {
        await using var host = await Seeded();

        var answer = await host.Http.Ask(Get("/sindri/linear/connection", ItemScenarios.Session("demo")));

        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var body = JsonDocument.Parse(answer.Body);
        Assert.Equal(Fenced + "Engineering</untrusted>", body.RootElement.GetProperty("teams")[0].GetProperty("name").GetString());
    }

    // why: what a Linear issue tick stores: the key's owner and one team's pickers
    private static async Task<GoldenHost> Seeded()
    {
        var host = await GoldenHost.Start(temporary: true, Token, Profile);
        var at = KnownInstants.Epoch;
        var identity = await host.App.Services.GetRequiredService<ISourceIdentityStore>().Write(new SourceIdentity(LinearSourceIds.Identity, "linear:user/00000000-0000-4000-8000-0000000000a1", "Joi Example", at), Token);
        var team = await host.App.Services.GetRequiredService<ILinearLookupStore>().ReplaceTeam(
            new LinearTeamLookups(
                ExternalId.From("00000000-0000-4000-8000-0000000000e1"),
                "ENG",
                [new LinearLookupState(ExternalId.From("00000000-0000-4000-8000-000000000051"), "Todo", "unstarted", 1)],
                [],
                [new LinearLookupMember(ExternalId.From("00000000-0000-4000-8000-0000000000a2"), "Sam Lee", DisplayName: null, Active: true)],
                [],
                "Engineering",
                at),
            Token);
        Assert.True(identity.IsSuccess && team.IsSuccess, identity.IsError ? identity.Error.ToString() : team.IsError ? team.Error.ToString() : null);
        return host;
    }
}
