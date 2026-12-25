using System.Globalization;
using System.Net;
using System.Text.Json;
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

    // Linear's project as GET /sindri/linear/projects/{project} reads it live: led by LeadId, from 2026-01-05 to 2026-02-27
    private static RoutedApi Live(string route = Id, string description = "Rebuild [checkout](https://docs.example/checkout).") => new RoutedApi().OnRaw($"{Projects}/{route}", HttpStatusCode.OK,
        $$"""{"project":"linear:project/{{Id}}","name":"Checkout rewrite","description":"{{description}}","url":null,"state":"started","leadId":"{{LeadId}}","startDate":"2026-01-05","targetDate":"2026-02-27","teams":["ENG"],"updatedAt":"2026-01-01T00:00:00Z"}""");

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
        Expect.Sequence(["ENG", "OPS"], sent.GetProperty("teams").EnumerateArray().Select(static t => t.GetString()));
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
        var api = Live(route).OnPostRaw($"{Projects}/{route}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", typed, "--name", "Billing", "--clear-lead", "--target", "2026-03-31");

        Assert.Equal((0, $"edited linear:project/{Id}\n", string.Empty), (code, Out, _error.ToString()));
        var sent = Body(api);
        Assert.Equal("""{"name":"Billing","lead":null,"targetDate":"2026-03-31"}""", sent.GetProperty("set").GetRawText().Replace(" ", string.Empty, StringComparison.Ordinal).ReplaceLineEndings(string.Empty));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_edit_with_nothing_to_change_says_so()
    {
        var api = Live().OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("true"));

        Assert.Equal((0, $"nothing to change on linear:project/{Id}\n"), (await Run(api, "edit", Id, "--name", "Billing"), Out));
    }

    // why: Sindri's stored copy is one projects feed tick old, has no start date and nothing of a project that isn't on the Projects page; Linear's live values cover all three (#5489)
    [Fact, Trait("Lane", "unit")]
    public async Task Edit_reads_the_project_live_and_sends_Linears_value_of_every_field_it_changes_as_the_opened_one()
    {
        var api = Live().OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        var code = await Run(api, "edit", Key, "--name", "a", "--description", "b", "--clear-lead", "--start", "2026-01-12", "--target", "2026-03-31");

        Assert.Equal((0, string.Empty), (code, Err));
        Assert.Equal($$"""{"name":"Checkout rewrite","description":"Rebuild [checkout](https://docs.example/checkout).","lead":"{{LeadId}}","startDate":"2026-01-05","targetDate":"2026-02-27"}""", Opened(api));
        Assert.Equal([("GET", $"{Projects}/{Id}"), ("POST", $"{Projects}/{Id}/change")], api.Calls.Select(static c => (c.Method, c.Path)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_sends_null_as_the_opened_value_of_a_field_Linear_has_none_for()
    {
        var api = new RoutedApi().OnRaw($"{Projects}/{Id}", HttpStatusCode.OK, View).OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        _ = await Run(api, "edit", Key, "--lead", "Sam Lee", "--start", "2026-01-12", "--description", "b");

        Assert.Equal("""{"description":"","lead":null,"startDate":null}""", Opened(api));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Edit_sends_no_opened_value_for_a_field_it_does_not_change()
    {
        var api = Live().OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.OK, Edited("false"));

        _ = await Run(api, "edit", Key, "--name", "a");

        Assert.Equal("""{"name":"Checkout rewrite"}""", Opened(api));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_that_changed_in_Linear_since_the_live_read_is_exit_1_with_the_conflict_on_stderr(bool json)
    {
        var api = Live().OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.Conflict, Served("linear-project-change", "conflict"));
        string[] args = json ? ["edit", Key, "--name", "a", "--json"] : ["edit", Key, "--name", "a"];

        var code = await Run(api, args);

        Assert.Equal((1, string.Empty, "SND-LINEAR-409 the project changed in Linear at 10:01; nothing was sent\nname in Linear now: Sync worker\n"), (code, Out, Err));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("token", "a text with a secret in it (open Linear)")]
    [InlineData("escape", "Sync\\x1bworker")]
    [InlineData("none", "nothing")]
    public async Task Linears_value_in_a_conflict_is_printed_without_its_secrets_and_control_characters(string value, string shown)
    {
        var secret = "ghp_" + new string('a', 36);   // why: built here, so no scan reads a token in this file
        var linear = value switch
        {
            "token" => secret,
            "escape" => "Sync\u001bworker",
            _ => null,
        };
        var body = $$"""{"type":"about:blank","title":"SND-LINEAR-409","status":409,"detail":"changed","fields":[{"field":"name","linear":{{JsonSerializer.Serialize(linear)}}}]}""";
        var api = Live().OnPostRaw($"{Projects}/{Id}/change", HttpStatusCode.Conflict, body);

        _ = await Run(api, "edit", Key, "--name", "a");

        Assert.Contains("name in Linear now: " + shown, Err, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, Err, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-LINEAR-005", HttpStatusCode.NotFound)]
    [InlineData("SND-AUTH-002", HttpStatusCode.Forbidden)]
    [InlineData("SND-LINEAR-010", HttpStatusCode.ServiceUnavailable)]
    public async Task An_edit_whose_live_read_fails_prints_that_error_and_sends_nothing(string code, HttpStatusCode status)
    {
        var api = new RoutedApi().OnRaw($"{Projects}/{Id}", status, $$"""{"type":"about:blank","title":"{{code}}","status":{{((int)status).ToString(CultureInfo.InvariantCulture)}},"detail":"no (fix: read this)"}""");

        var exit = await Run(api, "edit", Key, "--name", "a");

        Assert.Equal((2, string.Empty), (exit, Out));
        Assert.StartsWith(code + " ", Err, StringComparison.Ordinal);
        Assert.DoesNotContain(api.Calls, static c => c.Method == "POST");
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

    [Fact, Trait("Lane", "unit")]
    public async Task A_text_that_starts_with_two_dashes_goes_after_a_bare_two_dashes()
    {
        var api = new RoutedApi().OnPostRaw($"{Projects}/{Id}/updates", HttpStatusCode.OK, Posted);

        var code = await Run(api, "update", Id, "--health", "on-track", "--", "--dry-run shipped");

        Assert.Equal((0, "--dry-run shipped"), (code, Text(Body(api), "body")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_create_cut_off_while_it_waits_still_names_its_client_id()
    {
        using var cancel = new CancellationTokenSource();
        using var api = new CancelledApi(cancel);
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);

        _ = await Record.ExceptionAsync(() => new LinearProjectVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(["create", "Billing", "--team", "ENG", "--client-id", ClientId], cancel.Token));

        Assert.Contains("retry with --client-id " + ClientId, Err, StringComparison.Ordinal);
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

        Assert.Equal((0, "warning SND-API-001: Linear has it, but Sindri didn't record it; don't send it again\n"), (code, Err));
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
