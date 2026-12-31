using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing.Connections;

namespace Aw.Sindri.Tests.Connections;

/// <summary>The call_tool block's connection port (agent-first PR 16b): an 'mcp' connection's tools through the MCP client and a preset's rest actions through a signed request.</summary>
[Lane(TestLane.Integration)]
public sealed class ConnectionToolAdapterTests
{
    private const string Key = "mcp-key-SECRET-0001";
    private const string RestCredential = "rest-cred-0042";

    [Fact(Timeout = 60_000)]
    public async Task An_mcp_connections_tools_are_listed_and_a_call_reaches_the_server_with_its_arguments_and_no_key_in_the_result()
    {
        using var server = new FakeMcpServer(Key, ["search", "create_issue"]);
        using var http = new HttpClient();
        var world = new World(http);
        world.AddMcp("acme:tools", server.Endpoint, Key);

        var listed = await world.Adapter.ListTools("acme:tools", TestContext.Current.CancellationToken);
        var called = await world.Adapter.Call("acme:tools", "search", """{"q":"bug"}""", TestContext.Current.CancellationToken);

        Assert.Equal([("create_issue", "mcp"), ("search", "mcp")], listed.Value.Select(static t => (t.Name, t.Source)));
        Assert.Equal([("search", """{"q":"bug"}""")], server.Calls);
        Assert.Contains("\"tool\":\"search\"", called.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, called.Value, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_rest_presets_actions_are_listed_and_a_call_sends_a_signed_request_to_the_providers_host_only()
    {
        var provider = new Recording($$"""{"number":7,"echo":"{{RestCredential}}"}""");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var listed = await world.Adapter.ListTools("github:work", TestContext.Current.CancellationToken);
        var called = await world.Adapter.Call("github:work", "create_issue", """{"owner":"acme","repo":"app","title":"Crash on start"}""", TestContext.Current.CancellationToken);

        Assert.Contains(("create_issue", "rest"), listed.Value.Select(static t => (t.Name, t.Source)));
        var sent = Assert.Single(provider.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.github.com/repos/acme/app/issues", sent.Uri);
        Assert.Equal("Bearer " + RestCredential, sent.Authorization);
        Assert.Equal("""{"title":"Crash on start"}""", sent.Body);
        Assert.Equal(7, JsonNode.Parse(called.Value)!["number"]!.GetValue<int>());
        Assert.DoesNotContain(RestCredential, called.Value, StringComparison.Ordinal);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("fork/app", 12)]
    [InlineData("acme/app", 30_000)]
    [InlineData(null, 30_000)]
    public async Task Get_pull_preserves_both_repositories_even_when_the_description_exceeds_the_node_limit(string? head, int length)
    {
        var pull = new JsonObject
        {
            ["head"] = new JsonObject { ["repo"] = head is null ? null : new JsonObject { ["full_name"] = head } },
            ["base"] = new JsonObject { ["repo"] = new JsonObject { ["full_name"] = "acme/app" } },
            ["number"] = 42,
            ["body"] = new string('界', length),
        };
        var provider = new Recording(pull.ToJsonString());
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var called = await world.Adapter.Call("github:work", "get_pull", """{"owner":"acme","repo":"app","number":42}""",
            TestContext.Current.CancellationToken);

        Assert.True(called.IsSuccess);
        var sent = Assert.Single(provider.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://api.github.com/repos/acme/app/pulls/42", sent.Uri);
        Assert.Equal("Bearer " + RestCredential, sent.Authorization);
        var result = JsonNode.Parse(called.Value)!.AsObject();
        Assert.True(JsonNode.DeepEquals(pull["head"], result["head"]));
        Assert.True(JsonNode.DeepEquals(pull["base"], result["base"]));
        if (length == 12)
        {
            Assert.True(JsonNode.DeepEquals(pull, result));
        }

        var output = new JsonObject { ["result"] = result };
        Assert.True(Encoding.UTF8.GetByteCount(output.ToJsonString()) <= NodeRunLimits.PayloadBytes);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_github_list_runs_action_reads_a_branchs_latest_runs_with_a_get_and_the_rest_as_the_query()
    {
        var provider = new Recording("""{"total_count":0,"workflow_runs":[]}""");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var called = await world.Adapter.Call("github:work", "list_runs", """{"owner":"o","repo":"r","branch":"main","per_page":"5"}""", TestContext.Current.CancellationToken);

        Assert.True(called.IsSuccess);
        var sent = Assert.Single(provider.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://api.github.com/repos/o/r/actions/runs?branch=main&per_page=5", sent.Uri);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_github_list_runs_action_projects_compact_run_fields_and_keeps_twenty_large_runs_under_the_node_output_cap()
    {
        var raw = BulkyWorkflowRunsPayload(count: 20);
        Assert.True(Encoding.UTF8.GetByteCount(raw) > NodeRunLimits.PayloadBytes * 3);
        var provider = new Recording(raw);
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var called = await world.Adapter.Call("github:work", "list_runs", """{"owner":"acme","repo":"app","branch":"main","per_page":"20"}""", TestContext.Current.CancellationToken);

        Assert.True(called.IsSuccess);
        Assert.True(Encoding.UTF8.GetByteCount(called.Value) < 12_000);
        var root = Assert.IsType<JsonObject>(JsonNode.Parse(called.Value));
        Assert.Equal(20, root["total_count"]!.GetValue<int>());
        var runs = Assert.IsType<JsonArray>(root["workflow_runs"]);
        Assert.Equal(20, runs.Count);
        AssertCompactCompletedRun(Assert.IsType<JsonObject>(runs[0]));
        var inProgress = Assert.IsType<JsonObject>(runs[1]);
        Assert.True(inProgress.ContainsKey("conclusion"));
        Assert.Null(inProgress["conclusion"]);
        Assert.False(inProgress.ContainsKey("repository"));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("[1,2,3]")]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("gateway timeout")]
    public async Task The_github_list_runs_action_returns_unexpected_response_shapes_untouched(string body)
    {
        var provider = new Recording(body);
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var called = await world.Adapter.Call("github:work", "list_runs", """{"owner":"acme","repo":"app"}""", TestContext.Current.CancellationToken);

        Assert.True(called.IsSuccess);
        Assert.Equal(body, called.Value);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_github_close_issue_action_patches_the_issue_with_state_closed()
    {
        var provider = new Recording("""{"number":42,"state":"closed"}""");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var listed = await world.Adapter.ListTools("github:work", TestContext.Current.CancellationToken);
        var called = await world.Adapter.Call("github:work", "close_issue", """{"owner":"acme","repo":"app","number":42}""", TestContext.Current.CancellationToken);

        Assert.Contains(("close_issue", "rest"), listed.Value.Select(static t => (t.Name, t.Source)));
        Assert.True(called.IsSuccess);
        var sent = Assert.Single(provider.Requests);
        Assert.Equal(HttpMethod.Patch, sent.Method);
        Assert.Equal("https://api.github.com/repos/acme/app/issues/42", sent.Uri);
        Assert.Equal("""{"state":"closed"}""", sent.Body);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_github_get_pr_checks_action_reads_commit_check_runs_with_query_params()
    {
        var provider = new Recording("""{"total_count":2,"check_runs":[]}""");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var listed = await world.Adapter.ListTools("github:work", TestContext.Current.CancellationToken);
        var called = await world.Adapter.Call("github:work", "get_pr_checks", """{"owner":"acme","repo":"app","ref":"abc123","status":"completed","per_page":"50"}""", TestContext.Current.CancellationToken);

        Assert.Contains(("get_pr_checks", "rest"), listed.Value.Select(static t => (t.Name, t.Source)));
        Assert.True(called.IsSuccess);
        var sent = Assert.Single(provider.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://api.github.com/repos/acme/app/commits/abc123/check-runs?status=completed&per_page=50", sent.Uri);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_path_argument_with_a_quote_is_url_escaped_as_the_value_it_is_not_as_json_text()
    {
        var provider = new Recording("{}");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var called = await world.Adapter.Call("github:work", "create_issue", """{"owner":"a\"b","repo":"app","title":"t"}""", TestContext.Current.CancellationToken);

        Assert.True(called.IsSuccess);
        var sent = Assert.Single(provider.Requests);
        Assert.DoesNotContain("u0022", sent.Uri, StringComparison.Ordinal);   // the JSON escape of the quote, kept by Trim('"') today
        Assert.DoesNotContain("%5C", sent.Uri, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_missing_connection_is_SND_CONN_001_and_an_unknown_action_or_a_missing_path_argument_sends_nothing()
    {
        var provider = new Recording("{}");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("github:work", "github", RestCredential);

        var missing = await world.Adapter.ListTools("nope:x", TestContext.Current.CancellationToken);
        var unknown = await world.Adapter.Call("github:work", "delete_everything", "{}", TestContext.Current.CancellationToken);
        var partial = await world.Adapter.Call("github:work", "create_issue", """{"owner":"acme"}""", TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.ConnectionNotFound.Code, missing.Error.Code);
        Assert.True(unknown.IsError);
        Assert.True(partial.IsError);
        Assert.Empty(provider.Requests);
    }

    [Fact(Timeout = 60_000)]
    public async Task Post_message_refuses_the_messages_connection()
    {
        var provider = new Recording("{}");
        using var http = new HttpClient(provider, disposeHandler: false);
        var world = new World(http);
        world.AddRest("slack:messages", preset: null, RestCredential);

        var called = await world.Adapter.Call("slack:messages", "post_message", """{"channel":"C123","text":"hi"}""", TestContext.Current.CancellationToken);

        Assert.True(called.IsError);
        Assert.Empty(provider.Requests);
    }

    private static void AssertCompactCompletedRun(JsonObject run)
    {
        Assert.Equal(52856956749L, run["id"]!.GetValue<long>());
        Assert.Equal(123456L, run["workflow_id"]!.GetValue<long>());
        Assert.Equal("CI", run["name"]!.GetValue<string>());
        Assert.Equal("fix(workflows): compact list_runs", run["display_title"]!.GetValue<string>());
        Assert.Equal("00a3fbd33f000000000000000000000000000000", run["head_sha"]!.GetValue<string>());
        Assert.Equal("main", run["head_branch"]!.GetValue<string>());
        Assert.Equal("push", run["event"]!.GetValue<string>());
        Assert.Equal("completed", run["status"]!.GetValue<string>());
        Assert.Equal("failure", run["conclusion"]!.GetValue<string>());
        Assert.Equal("https://github.com/acme/app/actions/runs/52856956749", run["html_url"]!.GetValue<string>());
        Assert.Equal("2026-12-30T23:08:11Z", run["created_at"]!.GetValue<string>());
        Assert.Equal("2026-12-30T23:12:45Z", run["updated_at"]!.GetValue<string>());
        Assert.Equal(4821, run["run_number"]!.GetValue<int>());
        Assert.Equal(2, run["run_attempt"]!.GetValue<int>());
        var repo = Assert.IsType<JsonObject>(run["repository"]);
        Assert.Equal("full_name", Assert.Single(repo).Key);
        Assert.Equal("acme/app", repo["full_name"]!.GetValue<string>());
        Assert.False(run.ContainsKey("head_repository"));
        Assert.False(run.ContainsKey("actor"));
        Assert.False(run.ContainsKey("triggering_actor"));
        Assert.False(run.ContainsKey("head_commit"));
        Assert.False(run.ContainsKey("referenced_workflows"));
    }

    private static string BulkyWorkflowRunsPayload(int count)
    {
        var filler = new string('x', 4000);
        var runs = new JsonArray();
        for (var i = 0; i < count; i++)
        {
            var run = new JsonObject
            {
                ["id"] = 52856956749L + i,
                ["workflow_id"] = 123456L,
                ["name"] = "CI",
                ["display_title"] = "fix(workflows): compact list_runs",
                ["head_sha"] = "00a3fbd33f000000000000000000000000000000",
                ["head_branch"] = "main",
                ["event"] = "push",
                ["status"] = i == 1 ? "in_progress" : "completed",
                ["conclusion"] = i == 1 ? null : "failure",
                ["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/acme/app/actions/runs/{52856956749L + i}"),
                ["created_at"] = "2026-12-30T23:08:11Z",
                ["updated_at"] = "2026-12-30T23:12:45Z",
                ["run_number"] = 4821 - i,
                ["run_attempt"] = 2,
                ["head_repository"] = new JsonObject { ["full_name"] = "acme/app", ["urls"] = filler },
                ["actor"] = new JsonObject { ["login"] = "octocat", ["bio"] = filler },
                ["triggering_actor"] = new JsonObject { ["login"] = "octocat", ["bio"] = filler },
                ["head_commit"] = new JsonObject { ["id"] = "00a3fbd", ["message"] = filler },
                ["referenced_workflows"] = new JsonArray(new JsonObject { ["path"] = ".github/workflows/ci.yml" }),
            };
            if (i != 1)
            {
                run["repository"] = new JsonObject { ["full_name"] = "acme/app", ["url"] = "https://api.github.com/repos/acme/app", ["owner"] = new JsonObject { ["login"] = "acme", ["meta"] = filler } };
            }

            runs.Add(run);
        }

        return new JsonObject { ["total_count"] = count, ["workflow_runs"] = runs }.ToJsonString();
    }

    private sealed record Sent(HttpMethod Method, string Uri, string? Authorization, string? Body);

    private sealed class Recording(string answer) : HttpMessageHandler
    {
        public List<Sent> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Sent(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class World
    {
        private readonly InMemoryConnectionStore _store = new();
        private readonly FakeConnectionSecrets _secrets = new();

        public World(HttpClient http)
        {
            Adapter = new ConnectionToolAdapter(_store, _secrets, new McpConnectionClient(http), http, new RedactingScrubber(Redactor.Default));
        }

        public ConnectionToolAdapter Adapter { get; }

        public void AddMcp(string name, Uri server, string key) => Add(name, ConnectionKind.Mcp, preset: null, new Dictionary<string, string>(StringComparer.Ordinal) { ["serverUrl"] = server.ToString() }, key);

        public void AddRest(string name, string? preset, string token) => Add(name, ConnectionKind.OAuth, preset, new Dictionary<string, string>(StringComparer.Ordinal), token);

        private void Add(string name, ConnectionKind kind, string? preset, Dictionary<string, string> config, string token)
        {
            var parsed = ConnectionName.Parse(name).Value;
            var pointer = _secrets.Store(parsed, new TokenSet(token, RefreshToken: null, ExpiresAt: null)).Value;
            _ = _store.Upsert(ConnectionSamples.Oauth(parsed) with { Kind = kind, Preset = preset, Config = config, SecretPointer = pointer }, CancellationToken.None).AsTask().Result;
        }
    }
}
