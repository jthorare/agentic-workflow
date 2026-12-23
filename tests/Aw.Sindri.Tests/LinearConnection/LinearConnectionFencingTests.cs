using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearConnection;

/// <summary>GET /sindri/linear/connection: a team's name is Linear's text, so a session reads it inside the untrusted fence and a person reads it plain.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearConnectionFencingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_reads_each_team_name_inside_the_fence()
    {
        var name = await FirstTeamName("session");

        Assert.StartsWith("""<untrusted source="linear:team">""", name, StringComparison.Ordinal);
        Assert.Contains("Engineering", name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_person_reads_each_team_name_plain()
    {
        var name = await FirstTeamName("connected");

        Assert.Equal("Engineering", name);
    }

    [Fact]
    public async Task A_session_that_lists_a_keys_teams_reads_the_names_fenced_and_the_keys_plain()
    {
        var team = await FirstTeam("linear-connection-teams", "session");

        Assert.StartsWith("""<untrusted source="linear:team">""", team.GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.Equal("ENG", team.GetProperty("key").GetString());   // why: a save names teams by key, so it goes back in as it came
        Assert.Equal("00000000-0000-4000-8000-0000000000e1", team.GetProperty("id").GetString());
    }

    [Fact]
    public async Task A_person_who_lists_a_keys_teams_reads_the_names_plain()
    {
        var team = await FirstTeam("linear-connection-teams", "two-teams");

        Assert.Equal("Engineering", team.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_read_that_asks_for_fence_1_gets_the_names_fenced_without_a_session()
    {
        await using var host = await LinearConnectionScenarios.Start("connected", Token);
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);

        using var body = JsonDocument.Parse((await host.Http.Ask(Get("/sindri/linear/connection?fence=1", ItemScenarios.Human(host)))).Body);

        Assert.StartsWith("""<untrusted source="linear:team">""", body.RootElement.GetProperty("teams")[0].GetProperty("name").GetString(), StringComparison.Ordinal);
    }

    private static async Task<string?> FirstTeamName(string scenario) => (await FirstTeam("linear-connection", scenario)).GetProperty("name").GetString();

    // why: the scenario name picks the caller, a session for "session" and the owner for any other
    private static async Task<JsonElement> FirstTeam(string slug, string scenario)
    {
        await using var host = await LinearConnectionScenarios.Start(scenario, Token);
        using var body = JsonDocument.Parse(await LinearConnectionScenarios.Body(host, slug, scenario, Token));
        return body.RootElement.GetProperty("teams")[0].Clone();
    }
}
