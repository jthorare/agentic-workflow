using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;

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

    // why: the scenario name picks the caller, a session for "session" and the owner for any other
    private static async Task<string?> FirstTeamName(string scenario)
    {
        await using var host = await LinearConnectionScenarios.Start(scenario, Token);
        using var body = JsonDocument.Parse(await LinearConnectionScenarios.Body(host, "linear-connection", scenario, Token));
        return body.RootElement.GetProperty("teams")[0].GetProperty("name").GetString();
    }
}
