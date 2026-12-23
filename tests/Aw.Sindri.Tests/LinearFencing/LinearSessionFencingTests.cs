using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Testing;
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

    [Theory]
    [InlineData("name")]
    [InlineData("description")]
    public async Task A_session_that_sends_back_what_it_read_writes_no_marking(string field)
    {
        var writes = LinearProjectWriteScenarios.Writes("linear-project-change", "applied");
        await using var host = await Project(writes);
        var read = await host.Http.Ask(Get(Route, ItemScenarios.Session("demo")));
        using var project = JsonDocument.Parse(read.Body);
        var value = project.RootElement.GetProperty(field).GetRawText();

        var answer = await host.Http.Ask(Post(Route + "/change", $$$"""{"opened":{"{{{field}}}":{{{value}}}},"set":{"{{{field}}}":{{{value}}}}}""", ItemScenarios.Session("demo")));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        var after = await host.Http.Ask(Get(Route, ItemScenarios.Human(host)));
        Assert.DoesNotContain("untrusted", after.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_that_adds_words_around_the_marking_is_refused_and_nothing_is_written()
    {
        var writes = LinearProjectWriteScenarios.Writes("linear-project-change", "applied");
        await using var host = await Project(writes);

        var answer = await host.Http.Ask(Post(Route + "/change", """{"set":{"name":"New <untrusted source=\"sindri:project\">Sync worker</untrusted>"}}""", ItemScenarios.Session("demo")));

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
    }

    private const string Route = $"/sindri/linear/projects/{LinearProjectWriteScenarios.ProjectId}";

    private static async Task<GoldenHost> Project(FakeContextLinearProjectWrites writes)
    {
        var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, extra: services => LinearProjectWriteScenarios.Wire(services, writes));
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);
        return host;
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
