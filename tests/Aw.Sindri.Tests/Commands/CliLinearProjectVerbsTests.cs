using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri linear project create|edit|update' (#4980): what each sends, what it prints, its exit codes, and the shapes refused before any call.</summary>
public sealed class CliLinearProjectVerbsTests : IDisposable
{
    private const string Projects = "/sindri/linear/projects";
    private const string Id = "00000000-0000-4000-8000-0000000000b1";
    private const string Key = "linear:project/" + Id;
    private const string ClientId = "5d0a4f6e-3b1c-4c0e-9a57-2f1d8c9b7e02";
    private const string LeadId = "00000000-0000-4000-8000-0000000000a9";
    private const string View = $$"""{"project":"linear:project/{{Id}}","name":"Billing","description":"","url":"https://linear.app/acme/project/billing-0a1b2c3d4e5f","state":"backlog","leadId":null,"startDate":null,"targetDate":null,"teams":["ENG"],"updatedAt":"2026-01-01T00:00:00Z"}""";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private async Task<int> Run(RoutedApi api, params string[] args)
    {
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);
        return await new LinearProjectVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, TestContext.Current.CancellationToken);
    }

    private static string Served(string slug, string scenario) => File.ReadAllText(Golden.SourcePath(typeof(CliLinearProjectVerbsTests).Assembly, ApiGolden.PathOf(slug, scenario)));

    // the page's card of the project: what Sindri stores ('led' is the owner's own, 'attached' is led by Sam Lee and has no description)
    private static RoutedApi Stored(string typed, string scenario = "led", string? leadId = LeadId) => new RoutedApi().OnRaw("/sindri/projects/" + Uri.EscapeDataString(typed), HttpStatusCode.OK, Card(scenario, leadId));

    private static string Card(string scenario, string? leadId)
    {
        var answer = JsonNode.Parse(Served("projects-id", scenario))!;
        answer["project"]!["lead"]!["id"] = leadId;
        return answer.ToJsonString();
    }

    private static string Created(string clientId) => $$"""{"outcome":"applied","clientId":"{{clientId}}","project":{{View}},"slow":false}""";

    private static string Edited(string alreadyApplied) => $$"""{"outcome":"applied","alreadyApplied":{{alreadyApplied}},"project":{{View}},"slow":false}""";

    private static JsonElement Body(RoutedApi api)
    {
        using var document = JsonDocument.Parse(api.Calls[^1].Body!);
        return document.RootElement.Clone();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_sends_every_team_and_field_and_prints_the_key_and_the_url()
    {
        var api = new RoutedApi().OnPostRaw(Projects, HttpStatusCode.Created, Created(ClientId));

        var code = await Run(api, "create", "Billing", "--team", "ENG", "--team", "OPS", "--lead", "Sam Lee", "--start", "2026-01-12", "--client-id", ClientId);

        Assert.Equal((0, $"created linear:project/{Id}  https://linear.app/acme/project/billing-0a1b2c3d4e5f\n", string.Empty), (code, Out, _error.ToString()));
        var sent = Body(api);
        Assert.Equal((ClientId, "Billing", "Sam Lee", "2026-01-12"), (Text(sent, "clientId"), Text(sent, "name"), Text(sent, "lead"), Text(sent, "startDate")));
        Expect.Sequence(["ENG", "OPS"], sent.GetProperty("teams").EnumerateArray().Select(static t => t.GetString()!));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Create_mints_a_client_id_of_its_own_when_none_is_given()
    {
        var api = new RoutedApi().OnPostRaw(Projects, HttpStatusCode.Created, Created(ClientId));

        _ = await Run(api, "create", "Billing", "--team", "ENG");
        var first = Text(Body(api), "clientId");
        _ = await Run(api, "create", "Billing", "--team", "ENG");

        Assert.True(Guid.TryParseExact(first, "D", out _));
        Assert.NotEqual(first, Text(Body(api), "clientId"), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Id, Id)]
    [InlineData("linear:project/" + Id, Id)]
    [InlineData("https://linear.app/acme/project/billing-0a1b2c3d4e5f", "0a1b2c3d4e5f")]
    public async Task Edit_takes_an_id_a_key_or_a_url_and_sends_only_the_fields_given(string typed, string route)
    {
        var api = Stored(typed == Id ? Key : typed).OnPostRaw($"{Projects}/{route}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", typed, "--name", "Billing", "--clear-lead", "--target", "2026-03-31");

        Assert.Equal((0, $"edited linear:project/{Id}\n", string.Empty), (code, Out, _error.ToString()));
        var sent = Body(api);
        Assert.Equal("""{"name":"Billing","lead":null,"targetDate":"2026-03-31"}""", sent.GetProperty("set").GetRawText().Replace(" ", string.Empty, StringComparison.Ordinal).ReplaceLineEndings(string.Empty));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_edit_with_nothing_to_change_says_so()
    {
        var api = Stored(Key).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("true"));

        Assert.Equal((0, $"nothing to change on linear:project/{Id}\n"), (await Run(api, "edit", Id, "--name", "Billing"), Out));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("led", """{"name":"Checkout rewrite","description":"Rebuild checkout on the new payments API.","lead":"00000000-0000-4000-8000-0000000000a9","targetDate":"2026-01-31"}""")]
    [InlineData("attached", """{"name":"Mobile app","description":"","lead":"00000000-0000-4000-8000-0000000000a9","targetDate":null}""")]
    public async Task Edit_sends_the_stored_value_of_every_field_it_changes_so_Linears_newer_one_is_a_conflict(string stored, string opened)
    {
        var api = Stored(Key, stored).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", Key, "--name", "a", "--description", "b", "--clear-lead", "--target", "2026-03-31");

        Assert.Equal((0, string.Empty), (code, _error.ToString()));
        Assert.Equal(opened, Opened(api));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("led")]
    [InlineData("attached")]
    public async Task Edit_says_it_could_not_compare_a_lead_whose_id_Sindri_does_not_have(string stored)
    {
        var api = Stored(Key, stored, leadId: null).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", Key, "--clear-lead");

        Assert.Equal((0, "{}", "not compared with Linear, Sindri has no stored value: lead\n"), (code, Opened(api), Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_sends_no_opened_value_for_a_field_it_does_not_change()
    {
        var api = Stored(Key).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        _ = await Run(api, "edit", Key, "--name", "a");

        Assert.Equal("""{"name":"Checkout rewrite"}""", Opened(api));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_that_changed_in_Linear_is_exit_1_with_the_conflict_on_stderr(bool json)
    {
        var api = Stored(Key).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.Conflict, Served("linear-project-change", "conflict"));
        string[] args = json ? ["edit", Key, "--name", "a", "--json"] : ["edit", Key, "--name", "a"];

        var code = await Run(api, args);

        Assert.Equal((1, string.Empty, "SND-LINEAR-409 the project changed in Linear at 10:01; nothing was sent\nif you made the last edit yourself, wait for the next projects sync and try again\n"), (code, Out, Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_says_which_fields_it_could_not_compare_because_Sindri_stores_no_start_date()
    {
        var api = Stored(Key).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", Key, "--name", "a", "--start", "2026-01-12");

        Assert.Equal((0, "not compared with Linear, Sindri has no stored value: startDate\n"), (code, Err));
        Assert.Equal("""{"name":"Checkout rewrite"}""", Opened(api));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_does_not_compare_an_attached_projects_target_because_it_may_be_the_owners_own()
    {
        var card = Served("projects-id", "attached").Replace("\"target\": null", "\"target\": \"2026-02-01\"", StringComparison.Ordinal);
        var api = new RoutedApi().OnRaw("/sindri/projects/" + Uri.EscapeDataString(Key), HttpStatusCode.OK, card).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        _ = await Run(api, "edit", Key, "--target", "2026-03-31");

        Assert.Equal(("{}", "not compared with Linear, Sindri has no stored value: targetDate\n"), (Opened(api), Err));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_of_a_project_that_is_not_on_the_page_is_sent_and_says_nothing_was_compared()
    {
        var api = new RoutedApi().OnRaw("/sindri/projects/" + Uri.EscapeDataString(Key), HttpStatusCode.NotFound, """{"type":"about:blank","title":"SND-PROJECT-404","status":404,"detail":"No project"}""")
            .OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", Key, "--name", "a", "--clear-lead");

        Assert.Equal((0, $"edited {Key}\n", "not compared with Linear, Sindri has no stored value: name, lead\n"), (code, Out, Err));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("create", "Billing", "--team", "ENG")]
    [InlineData("update", Id, "text", "--health", "on-track")]
    public async Task An_answer_that_never_came_prints_the_client_id_to_retry_with(params string[] args)
    {
        using var api = new LostAnswerApi();
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);

        var code = await new LinearProjectVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(args, TestContext.Current.CancellationToken);

        using var sent = JsonDocument.Parse(api.Body!);
        Assert.Equal((1, string.Empty), (code, Out));
        Assert.Contains("retry with --client-id " + Text(sent.RootElement, "clientId"), Err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-LINEAR-011", HttpStatusCode.GatewayTimeout, true)]
    [InlineData("SND-API-005", HttpStatusCode.InternalServerError, true)]
    [InlineData("SND-AUTH-002", HttpStatusCode.Forbidden, false)]
    [InlineData("SND-LINEAR-006", HttpStatusCode.BadRequest, false)]
    public async Task Only_an_error_that_may_hide_a_write_names_the_client_id(string code, HttpStatusCode status, bool named)
    {
        var api = new RoutedApi().OnPostRaw(Projects, status, $$"""{"type":"about:blank","title":"{{code}}","status":{{((int)status).ToString(CultureInfo.InvariantCulture)}},"detail":"no (fix: read this)"}""");

        Assert.Equal(2, await Run(api, "create", "Billing", "--team", "ENG", "--client-id", ClientId));

        Assert.Equal(named, Err.Contains("retry with --client-id " + ClientId, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_write_Sindri_kept_no_record_of_is_done_and_says_not_to_send_it_again()
    {
        var api = new RoutedApi().OnPostRaw(Projects, HttpStatusCode.Created, Created(ClientId)[..^1] + ""","warning":"SND-API-001"}""");

        var code = await Run(api, "create", "Billing", "--team", "ENG");

        Assert.Equal((0, "warning SND-API-001: Linear has it, but Sindri didn't store it; don't send it again\n"), (code, Err));
        Assert.StartsWith("created " + Key, Out, StringComparison.Ordinal);
    }

    private string Err => _error.ToString().ReplaceLineEndings("\n");

    private static string Opened(RoutedApi api) => Body(api).TryGetProperty("opened", out var opened) && opened.ValueKind == JsonValueKind.Object
        ? "{" + string.Join(',', opened.EnumerateObject().Select(static f => $"\"{f.Name}\":{f.Value.GetRawText()}")) + "}"
        : "{}";

    [Theory, Trait("Lane", "unit")]
    [InlineData("on-track", "onTrack")]
    [InlineData("at-risk", "atRisk")]
    [InlineData("off-track", "offTrack")]
    public async Task Update_sends_Linears_word_for_the_health(string typed, string sent)
    {
        var api = new RoutedApi().OnPostRaw($"{Projects}/{Id}/updates", HttpStatusCode.OK, Posted);

        var code = await Run(api, "update", Id, "Slipped a week.", "--health", typed);

        Assert.Equal((0, $"posted an update on linear:project/{Id} ({ClientId})\n"), (code, Out));
        Assert.Equal((sent, "Slipped a week."), (Text(Body(api), "health"), Text(Body(api), "body")));
    }

    private static string Posted => $$"""{"outcome":"applied","clientId":"{{ClientId}}","project":"linear:project/{{Id}}","update":{"id":"{{ClientId}}","health":"atRisk","body":"b","authorId":"u1","createdAt":"2026-01-01T00:00:00Z"},"slow":false}""";

    [Fact, Trait("Lane", "unit")]
    public async Task Json_prints_the_answer_as_it_came()
    {
        var api = new RoutedApi().OnPostRaw($"{Projects}/{Id}/updates", HttpStatusCode.OK, Posted);

        Assert.Equal((0, Posted + "\n"), (await Run(api, "update", Id, "b", "--health", "at-risk", "--json"), Out));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-AUTH-002", HttpStatusCode.Forbidden)]
    [InlineData("SND-LINEAR-011", HttpStatusCode.GatewayTimeout)]
    public async Task A_refusal_goes_to_stderr_with_exit_2(string code, HttpStatusCode status)
    {
        var api = new RoutedApi().OnPostRaw(Projects, status, $$"""{"type":"about:blank","title":"{{code}}","status":{{((int)status).ToString(CultureInfo.InvariantCulture)}},"detail":"no (fix: read this)"}""");

        Assert.Equal((2, string.Empty), (await Run(api, "create", "Billing", "--team", "ENG"), Out));
        Assert.StartsWith(code + " ", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("wave")]
    [InlineData("create", "Billing")]
    [InlineData("create", "--team", "ENG")]
    [InlineData("create", "Billing", "--team", "ENG", "--start", "soon")]
    [InlineData("create", "Billing", "--team", "ENG", "--lead")]
    [InlineData("create", "Billing", "--team", "ENG", "--health", "on-track")]
    [InlineData("edit", Id)]
    [InlineData("edit", Id, "--json")]
    [InlineData("edit", Id, "--lead", "Sam Lee", "--clear-lead")]
    [InlineData("edit", Id, "--name", "a", "--name", "b")]
    [InlineData("update", Id, "text")]
    [InlineData("update", Id, "text", "--health", "fine")]
    [InlineData("update", Id, "--health", "on-track")]
    public async Task A_bad_shape_is_the_usage_error_and_calls_nothing(params string[] args)
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, args));
        Assert.Contains("usage: sindri linear project", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_project_that_is_no_key_url_or_id_is_004_and_calls_nothing()
    {
        var api = new RoutedApi();

        Assert.Equal(2, await Run(api, "edit", "Billing", "--name", "x"));
        Assert.StartsWith("SND-PROJECT-004 ", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(api.Calls);
    }

    private static string Text(JsonElement body, string member) => body.GetProperty(member).GetString()!;   // why: every member these tests read is a string the verb always sends
}
