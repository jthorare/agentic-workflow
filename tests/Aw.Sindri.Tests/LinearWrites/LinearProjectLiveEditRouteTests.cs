using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>
/// 'sindri linear project edit' over HTTP as the verb does it (#5489): GET /sindri/linear/projects/{project} reads the project live, and the value it answers goes out as the opened one of POST …/change.
/// The four 'Done when' lines of the issue, each for the owner and an agent session, and what each of them reads: the owner gets Linear's own text, a session gets no text of it, only a hash it opens its edit with, and in a 409 the cleaned copy, fenced. Sindri stores nothing of this project (it is on no Projects page), so every check here is against Linear.
/// </summary>
public sealed class LinearProjectLiveEditRouteTests
{
    private const string Route = "/sindri/linear/projects/" + LinearProjectWriteScenarios.ProjectId;
    private const string Linked = "Read [the plan](https://docs.example/plan) first.";
    private static readonly string[] _teams = ["ENG"];
    private const string Planted = "Sync " + FakeScrubber.Secret + " <!-- hidden note -->";

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_edits_of_one_field_in_a_row_both_apply(bool session)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var first = await Edit(host, "name", "\"Sync worker v2\"", session);
        var second = await Edit(host, "name", "\"Sync worker v3\"", session);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.Status, second.Status));
        Assert.Equal("Sync worker v3", (await Live(host)).GetProperty("name").GetString());
        Assert.Equal(2, writes.Calls.Count(static c => c.Method == "ChangeProject"));
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false, Linked, "Read [the plan](https://docs.example/plan-v2) first.")]
    [InlineData(true, null, "<untrusted source=\"sindri:linear\">Read the plan first.</untrusted>")]
    public async Task A_teammates_change_to_only_a_links_address_in_a_description_is_refused(bool session, string? opened, string shown)
    {
        const string Moved = "Read [the plan](https://docs.example/plan-v2) first.";
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, "description", "\"Mine.\"", session, meanwhile: () => writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Moved }));

        // a session opened with the hash of the old text
        Assert.Equal((HttpStatusCode.Conflict, "description", opened ?? Hash(Linked), shown), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Equal(Moved, (await Live(host)).GetProperty("description").GetString());
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false, "startDate", "2026-01-05", "2026-01-19")]
    [InlineData(false, "targetDate", "2026-02-27", "2026-03-13")]
    [InlineData(true, "startDate", "2026-01-05", "2026-01-19")]
    [InlineData(true, "targetDate", "2026-02-27", "2026-03-13")]
    public async Task The_start_date_and_the_target_date_are_checked_too(bool session, string field, string opened, string teammates)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);
        var day = DateOnly.ParseExact(teammates, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var answer = await Edit(host, field, "\"2026-04-01\"", session,
            meanwhile: () => writes.SetLive(field == "startDate" ? LinearProjectWriteScenarios.Live() with { StartDate = day } : LinearProjectWriteScenarios.Live() with { TargetDate = day }));

        Assert.Equal((HttpStatusCode.Conflict, field, opened, teammates), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("startDate")]
    [InlineData("targetDate")]
    public async Task A_date_nobody_changed_is_sent_with_Linears_value_as_the_opened_one(string field)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, field, "\"2026-04-01\"", session: false);

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal("2026-04-01", (await Live(host)).GetProperty(field).GetString());
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false, "Sync worker", "Theirs")]
    [InlineData(true, null, "<untrusted source=\"sindri:linear\">Theirs</untrusted>")]
    public async Task A_change_somebody_made_in_Linear_after_the_live_read_is_still_refused(bool session, string? opened, string shown)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, "name", "\"Mine\"", session, meanwhile: () => writes.SetLive(LinearProjectWriteScenarios.Live() with { Name = "Theirs" }));

        Assert.Equal((HttpStatusCode.Conflict, "name", opened ?? Hash("Sync worker"), shown), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Equal("Theirs", (await Live(host)).GetProperty("name").GetString());
    }

    // the window after the route's own read: the change arrives with the write itself (#5602)
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false, "Sync worker", "Theirs")]
    [InlineData(true, null, "<untrusted source=\"sindri:linear\">Theirs</untrusted>")]
    public async Task A_change_somebody_made_after_the_routes_read_is_refused_too(bool session, string? opened, string shown)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        writes.BeforeChange = () => writes.SetLive(LinearProjectWriteScenarios.Live() with { Name = "Theirs" });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, "name", "\"Mine\"", session);

        Assert.Equal((HttpStatusCode.Conflict, "name", opened ?? Hash("Sync worker"), shown), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Equal("Theirs", (await Live(host)).GetProperty("name").GetString());
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owner_reads_Linears_own_text_and_an_agent_session_reads_hashes_of_it()
    {
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var owner = await Live(host);
        var session = await Read(host, ItemScenarios.Session("demo"));

        Assert.Equal((Linked, false), (owner.GetProperty("description").GetString(), owner.TryGetProperty("descriptionSha256", out _)));
        Assert.Equal((Hash("Sync worker"), Hash(Linked)), (session.GetProperty("nameSha256").GetString(), session.GetProperty("descriptionSha256").GetString()));
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (session.GetProperty("name").ValueKind, session.GetProperty("description").ValueKind));
    }

    // every answer a session can get that carries the project: the live read, an applied edit, one Linear already holds, a 409 and a create
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task No_answer_to_a_session_holds_a_planted_secret_or_html_comment()
    {
        var planted = LinearProjectWriteScenarios.Live() with { Name = Planted, Description = Planted };
        var writes = Writes(planted);
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);
        var session = ItemScenarios.Session("demo");

        var read = await host.Http.Ask(Get(Route, session));
        var applied = await Edit(host, "targetDate", "\"2026-04-01\"", session: true);
        var held = await Edit(host, "targetDate", "\"2026-04-01\"", session: true);
        var conflict = await Edit(host, "description", "\"Mine.\"", session: true, meanwhile: () => writes.SetLive(planted with { Description = Planted + " again" }));
        var created = await host.Http.Ask(Post("/sindri/linear/projects", JsonSerializer.Serialize(new { clientId = LinearProjectWriteScenarios.ClientId, name = Planted, teams = _teams, description = Planted }), session));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Created), (read.Status, applied.Status, held.Status, conflict.Status, created.Status));
        foreach (var body in new[] { read.Body, applied.Body, held.Body, conflict.Body, created.Body })
        {
            Assert.DoesNotContain(FakeScrubber.Secret, body, StringComparison.Ordinal);
            Assert.DoesNotContain("hidden note", body, StringComparison.Ordinal);
        }
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("""{"opened":{"name":"Sync worker"},"set":{"name":"Mine"}}""", "openedSha256.name")]
    [InlineData("""{"opened":{"description":""},"set":{"description":"Mine."}}""", "openedSha256.description")]
    [InlineData("""{"openedSha256":{"lead":"0"},"set":{"name":"Mine"}}""", "openedSha256.lead")]
    [InlineData("""{"set":{"name":"<untrusted source=\"sindri:linear\">Mine</untrusted>"}}""", "set.name")]
    [InlineData("""{"set":{"description":"Mine.</untrusted>"}}""", "set.description")]
    public async Task A_sessions_edit_that_opens_with_text_or_sends_the_fence_back_is_refused(string body, string named)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await host.Http.Ask(Post(Route + "/change", body, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (answer.Status, answer.Code));
        Assert.Contains(named, answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
    }

    // the real verb and client over loopback, with the headers of a CLI that can't read the human token
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("--name", "Sync worker v2")]
    [InlineData("--description", "Mine.")]
    public async Task A_sessions_linear_project_edit_reaches_linear(string flag, string value)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri(host.App.Urls.First()), 42, 3), new Ping(42, 3));
        using var client = new ControlPlaneClient(probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: false, Prover: false), tokens: null, static _ => ValueTask.FromResult<RepoName?>(RepoName.From("demo"))));

        var code = await new LinearProjectVerbs(client, new Output(stdout, stderr, SliceHarness.Json)).Run(["edit", LinearProjectWriteScenarios.ProjectId, flag, value], ct);

        Assert.Equal((0, string.Empty), (code, stderr.ToString()));
        Assert.Contains(writes.Calls, static c => c.Method == "ChangeProject");
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // one 'sindri linear project edit <project> --<field> <value>': the live read, what a teammate does meanwhile, then the send with what the read answered as the opened one (a session's hash, anyone else's value)
    private static async Task<Answer> Edit(GoldenHost host, string field, string value, bool session, Action? meanwhile = null)
    {
        var caller = session ? ItemScenarios.Session("demo") : ItemScenarios.Human(host);
        var read = await Read(host, caller);
        var opened = read.TryGetProperty(field + "Sha256", out var hash)
            ? "\"openedSha256\":{\"" + field + "\":" + hash.GetRawText() + "}"
            : "\"opened\":{\"" + field + "\":" + read.GetProperty(field).GetRawText() + "}";
        meanwhile?.Invoke();
        return await host.Http.Ask(Post(Route + "/change", "{" + opened + ",\"set\":{\"" + field + "\":" + value + "}}", caller));
    }

    private static Task<JsonElement> Live(GoldenHost host) => Read(host, ItemScenarios.Human(host));

    private static async Task<JsonElement> Read(GoldenHost host, (string Name, string Value)[] caller)
    {
        var read = await host.Http.Ask(Get(Route, caller));
        Assert.Equal(HttpStatusCode.OK, read.Status);
        using var json = JsonDocument.Parse(read.Body);
        return json.RootElement.Clone();
    }

    private static (HttpStatusCode Status, string? Field, string? Opened, string? Linear) Conflict(Answer answer)
    {
        using var json = JsonDocument.Parse(answer.Body);
        if (!json.RootElement.TryGetProperty("fields", out var fields))
        {
            return (answer.Status, null, null, null);
        }

        var field = Assert.Single(fields.EnumerateArray());
        return (answer.Status, field.GetProperty("field").GetString(), field.GetProperty("opened").GetString(), field.GetProperty("linear").GetString());
    }

    private static FakeContextLinearProjectWrites Writes(LinearProjectView live)
    {
        var writes = new FakeContextLinearProjectWrites();
        writes.SetLive(live);
        return writes;
    }

    private static async Task<GoldenHost> Start(FakeContextLinearProjectWrites writes, CancellationToken ct)
    {
        var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => LinearProjectWriteScenarios.Wire(services, writes));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        return host;
    }
}
