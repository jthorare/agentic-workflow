using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearFencing;

/// <summary>Linear text a session gets is always fenced. What a person reads is pinned by the routes' own goldens.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearSessionFencingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_reads_the_changes_since_its_marker_fenced()
    {
        await using var host = await LinearReadScenarios.Start("linear-since", "session", Token);

        using var body = JsonDocument.Parse(await LinearReadScenarios.Body(host, "linear-since", "session"));

        var items = body.RootElement.GetProperty("items");
        Fenced(items[0].GetProperty("title"));
        Fenced(items[1].GetProperty("actor").GetProperty("name"));
        Fenced(items[2].GetProperty("from"));
        Fenced(items[2].GetProperty("to"));
    }

    [Fact]
    public async Task A_session_reads_a_teams_lookups_fenced()
    {
        await using var host = await LinearReadScenarios.Start("linear-lookups", "session", Token);

        using var body = JsonDocument.Parse(await LinearReadScenarios.Body(host, "linear-lookups", "session"));

        Fenced(body.RootElement.GetProperty("team").GetProperty("name"));
        foreach (var list in (string[])["states", "members", "labels", "cycles"])
        {
            Fenced(body.RootElement.GetProperty(list)[0].GetProperty("name"));
        }
    }

    [Fact]
    public async Task A_session_that_changes_a_project_reads_it_back_fenced()
    {
        using var body = await Change("applied");

        Fenced(body.RootElement.GetProperty("project").GetProperty("name"));
        Fenced(body.RootElement.GetProperty("project").GetProperty("description"));
    }

    [Fact]
    public async Task A_session_that_loses_a_project_change_reads_Linears_values_fenced()
    {
        using var body = await Change("conflict");

        Fenced(body.RootElement.GetProperty("fields")[0].GetProperty("linear"));
        Fenced(body.RootElement.GetProperty("project").GetProperty("name"));
        Fenced(body.RootElement.GetProperty("project").GetProperty("description"));
    }

    private static void Fenced(JsonElement text) => Assert.StartsWith("<untrusted ", text.GetString(), StringComparison.Ordinal);

    private static async Task<JsonDocument> Change(string scenario)
    {
        await using var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml,
            extra: services => LinearProjectWriteScenarios.Wire(services, LinearProjectWriteScenarios.Writes("linear-project-change", scenario)));
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);
        var request = LinearProjectWriteScenarios.Request("linear-project-change", scenario, ItemScenarios.Session("demo"));
        return JsonDocument.Parse((await host.Http.Ask(request)).Body);
    }
}
