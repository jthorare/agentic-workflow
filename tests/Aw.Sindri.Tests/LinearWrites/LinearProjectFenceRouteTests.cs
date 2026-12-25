using System.Net;
using System.Text.Json;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>The untrusted fence on the Linear project routes: the writes refuse the fence of either source, and the answers that carry Linear's text are fenced.</summary>
public sealed class LinearProjectFenceRouteTests
{
    private const string Projects = "/sindri/linear/projects";
    private const string Route = Projects + "/" + LinearProjectWriteScenarios.ProjectId;
    private static readonly string[] _teams = ["ENG"];

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("""{"set":{"name":"<untrusted source=\"sindri:project\">Mine</untrusted> v2"}}""", "set.name")]
    [InlineData("""{"set":{"description":"<untrusted source=\"sindri:project\">Mine</untrusted> v2"}}""", "set.description")]
    public async Task A_sessions_edit_that_holds_the_fence_of_a_project_read_is_refused(string body, string named)
    {
        var writes = Writes();
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearProjectWriteScenarios.Start(writes, ct);

        var answer = await host.Http.Ask(Post(Route + "/change", body, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (answer.Status, answer.Code));
        Assert.Contains(named, answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("<untrusted source=\"sindri:linear\">Mine</untrusted>", "Plain.", "name holds")]
    [InlineData("<untrusted source=\"sindri:project\">Mine</untrusted> v2", "Plain.", "name holds")]
    [InlineData("Mine", "<untrusted source=\"sindri:linear\">Plain.</untrusted>", "description holds")]
    [InlineData("Mine", "<untrusted source=\"sindri:project\">Plain.</untrusted> More.", "description holds")]
    public async Task A_sessions_create_that_holds_a_fence_is_refused(string name, string description, string named)
    {
        var writes = Writes();
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearProjectWriteScenarios.Start(writes, ct);
        var body = JsonSerializer.Serialize(new { clientId = LinearProjectWriteScenarios.ClientId, name, teams = _teams, description });

        var answer = await host.Http.Ask(Post(Projects, body, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (answer.Status, answer.Code));
        Assert.Contains(named, answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "CreateProject");
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("<untrusted source=\"sindri:linear\">The worker slipped a week.</untrusted>")]
    [InlineData("<untrusted source=\"sindri:project\">The worker slipped a week.</untrusted> Still late.")]
    public async Task A_sessions_update_that_holds_a_fence_is_refused(string text)
    {
        var writes = Writes();
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearProjectWriteScenarios.Start(writes, ct);
        var body = JsonSerializer.Serialize(new { clientId = LinearProjectWriteScenarios.ClientId, health = "atRisk", body = text });

        var answer = await host.Http.Ask(Post(Route + "/updates", body, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (answer.Status, answer.Code));
        Assert.Contains("body holds", answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "PostProjectUpdate");
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(true, "<untrusted source=\"sindri:linear\">The worker slipped a week.</untrusted>")]
    [InlineData(false, "The worker slipped a week.")]
    public async Task A_posted_updates_text_comes_back_fenced_for_a_session(bool session, string shown)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearProjectWriteScenarios.Start(Writes(), ct);
        var caller = session ? ItemScenarios.Session("demo") : ItemScenarios.Human(host);

        var answer = await host.Http.Ask(LinearProjectWriteScenarios.Request("linear-project-update", "applied", caller));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(shown, json.RootElement.GetProperty("update").GetProperty("body").GetString());
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owner_who_asks_for_the_fence_reads_the_name_and_the_description_inside_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearProjectWriteScenarios.Start(Writes(), ct);

        var answer = await host.Http.Ask(Get(Route + "?fence=1", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(
            ("<untrusted source=\"sindri:linear\">Sync worker</untrusted>", "<untrusted source=\"sindri:linear\">Retry budgets and backoff</untrusted>"),
            (json.RootElement.GetProperty("name").GetString(), json.RootElement.GetProperty("description").GetString()));
    }

    private static FakeContextLinearProjectWrites Writes()
    {
        var writes = new FakeContextLinearProjectWrites();
        writes.SetLive(LinearProjectWriteScenarios.Live());
        return writes;
    }
}
