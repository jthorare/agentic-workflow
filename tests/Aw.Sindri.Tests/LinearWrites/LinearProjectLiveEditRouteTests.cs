using System.Net;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Trust;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>
/// 'sindri linear project edit' over HTTP as the verb does it (#5489): GET /sindri/linear/projects/{project} reads the project live, and the value it answers goes out as the opened one of POST …/change.
/// The four 'Done when' lines of the issue, and the read itself: the owner gets Linear's own text plain, an agent session gets it fenced. Sindri stores nothing of this project (it is on no Projects page), so every check here is against Linear.
/// </summary>
public sealed class LinearProjectLiveEditRouteTests
{
    private const string Route = "/sindri/linear/projects/" + LinearProjectWriteScenarios.ProjectId;
    private const string Linked = "Read [the plan](https://docs.example/plan) first.";

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Two_edits_of_one_field_in_a_row_both_apply()
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var first = await Edit(host, "name", "\"Sync worker v2\"");
        var second = await Edit(host, "name", "\"Sync worker v3\"");

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.Status, second.Status));
        Assert.Equal("Sync worker v3", (await Live(host)).GetProperty("name").GetString());
        Assert.Equal(2, writes.Calls.Count(static c => c.Method == "ChangeProject"));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_teammates_change_to_only_a_links_address_in_a_description_is_refused()
    {
        const string Moved = "Read [the plan](https://docs.example/plan-v2) first.";
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, "description", "\"Mine.\"", meanwhile: () => writes.SetLive(LinearProjectWriteScenarios.Live() with { Description = Moved }));

        Assert.Equal((HttpStatusCode.Conflict, "description", Linked, Moved), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Equal(Moved, (await Live(host)).GetProperty("description").GetString());
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("startDate", "2026-01-05", "2026-01-19")]
    [InlineData("targetDate", "2026-02-27", "2026-03-13")]
    public async Task The_start_date_and_the_target_date_are_checked_too(string field, string opened, string teammates)
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);
        var day = DateOnly.ParseExact(teammates, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var answer = await Edit(host, field, "\"2026-04-01\"", meanwhile: () => writes.SetLive(field == "startDate" ? LinearProjectWriteScenarios.Live() with { StartDate = day } : LinearProjectWriteScenarios.Live() with { TargetDate = day }));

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

        var answer = await Edit(host, field, "\"2026-04-01\"");

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal("2026-04-01", (await Live(host)).GetProperty(field).GetString());
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_change_somebody_made_in_Linear_after_the_live_read_is_still_refused()
    {
        var writes = Writes(LinearProjectWriteScenarios.Live());
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var answer = await Edit(host, "name", "\"Mine\"", meanwhile: () => writes.SetLive(LinearProjectWriteScenarios.Live() with { Name = "Theirs" }));

        Assert.Equal((HttpStatusCode.Conflict, "name", "Sync worker", "Theirs"), Conflict(answer));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "ChangeProject");
        Assert.Equal("Theirs", (await Live(host)).GetProperty("name").GetString());
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owner_reads_Linears_own_text_plain_and_an_agent_session_reads_it_fenced()
    {
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);

        var owner = await host.Http.Ask(Get(Route, ItemScenarios.Human(host)));
        var session = await host.Http.Ask(Get(Route, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (owner.Status, session.Status));
        using var plain = JsonDocument.Parse(owner.Body);
        using var fenced = JsonDocument.Parse(session.Body);
        Assert.Equal(("Sync worker", Linked), (plain.RootElement.GetProperty("name").GetString(), plain.RootElement.GetProperty("description").GetString()));
        Assert.Equal(Fenced("Sync worker"), fenced.RootElement.GetProperty("name").GetString());
        Assert.Equal(Fenced(Linked), fenced.RootElement.GetProperty("description").GetString());
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_edit_compares_the_text_inside_the_fence_and_answers_fenced()
    {
        var writes = Writes(LinearProjectWriteScenarios.Live() with { Description = Linked });
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(writes, ct);
        var read = await host.Http.Ask(Get(Route, ItemScenarios.Session("demo")));
        using var opened = JsonDocument.Parse(read.Body);
        var body = "{\"opened\":{\"description\":" + opened.RootElement.GetProperty("description").GetRawText() + "},\"set\":{\"description\":\"Mine.\"}}";

        var applied = await host.Http.Ask(Post(Route + "/change", body, ItemScenarios.Session("demo")));
        var stale = await host.Http.Ask(Post(Route + "/change", body.Replace("Mine.", "Again.", StringComparison.Ordinal), ItemScenarios.Session("demo")));

        Assert.Equal(HttpStatusCode.OK, applied.Status);
        using var answer = JsonDocument.Parse(applied.Body);
        Assert.Equal(Fenced("Mine."), answer.RootElement.GetProperty("project").GetProperty("description").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "description", Fenced(Linked), Fenced("Mine.")), Conflict(stale));
        using var conflict = JsonDocument.Parse(stale.Body);
        Assert.Equal(Fenced("Mine."), conflict.RootElement.GetProperty("project").GetProperty("description").GetString());
    }

    private static string Fenced(string text) => UntrustedFence.Wrap("sindri:project", author: null, text);

    // one 'sindri linear project edit <project> --<field> <value>': the live read, what a teammate does meanwhile, then the send with the read's value as the opened one
    private static async Task<Answer> Edit(GoldenHost host, string field, string value, Action? meanwhile = null)
    {
        var opened = (await Live(host)).GetProperty(field).GetRawText();
        meanwhile?.Invoke();
        return await host.Http.Ask(Post(Route + "/change", "{\"opened\":{\"" + field + "\":" + opened + "},\"set\":{\"" + field + "\":" + value + "}}", ItemScenarios.Human(host)));
    }

    private static async Task<JsonElement> Live(GoldenHost host)
    {
        var read = await host.Http.Ask(Get(Route, ItemScenarios.Human(host)));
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
