using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The routes a paired device reaches, as one reviewed list (issue 5561): the host's whole route table run through <see cref="RemoteRoutes"/>. A new route is
/// closed until someone lists it, and a change to what is open shows up as a diff of the golden file.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteRoutesTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private static readonly string[] _methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    // A body each post accepts, so its service runs and its owner check decides. What each one names doesn't exist here.
    private static readonly Dictionary<string, string> _bodies = new(StringComparer.Ordinal)
    {
        ["/app/ticket"] = """{"path":"/sindri/sessions/claude-code/x/terminal"}""",
        ["/sindri/agents/wake"] = """{"requestId":"00000000-0000-4000-8000-000000000001","source":"phone","card":"x","text":"t"}""",
        ["/sindri/agents/wake/cancel"] = """{"requestId":"00000000-0000-4000-8000-000000000001"}""",
        ["/sindri/board-cards"] = """{"board":"x","title":"t","localKey":"k"}""",
        ["/sindri/board-cards/archive"] = """{"card":"crd_00000000000000000000000000000001","archived":true}""",
        ["/sindri/board-cards/details"] = """{"card":"crd_00000000000000000000000000000001","notes":"n"}""",
        ["/sindri/board-cards/hands-off"] = """{"card":"x","on":true}""",
        ["/sindri/board-cards/link"] = """{"card":"x","kind":"pr","reference":"o/r#1"}""",
        ["/sindri/board-cards/merge"] = """{"card":"crd_00000000000000000000000000000001","pull":"o/r#1","base":"main","head":"0000000000000000000000000000000000000001","requestId":"00000000-0000-4000-8000-000000000001"}""",
        ["/sindri/board-cards/move"] = """{"card":"x","column":"Planned"}""",
        ["/sindri/board-cards/{}/proof/accept-baseline"] = """{"head":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","acceptAll":true}""",
        ["/sindri/board-cards/reopen"] = """{"card":"x","reason":"r"}""",
        ["/sindri/boards"] = """{"name":"RemoteRouteCheck"}""",
        ["/sindri/boards/{}/archive"] = """{"archived":true}""",
        ["/sindri/boards/{}/bindings"] = """{"column":"Todo","event":"enter","workflow":"wf-none"}""",
        ["/sindri/boards/{}/bindings/{}/state"] = """{"paused":true,"disabled":false}""",
        ["/sindri/boards/{}/settings"] = """{"autoMove":false}""",
        ["/sindri/boards/cards/{}/reply"] = """{"replyId":"00000000-0000-4000-8000-000000000001","text":"t","expectedVersion":1,"expectedTarget":"t"}""",
        ["/sindri/boards/cards/{}/reply/release"] = """{"replyId":"00000000-0000-4000-8000-000000000001"}""",
        ["/sindri/decisions/{}"] = """{"choice":"approve"}""",
        ["/sindri/home/rows/{}/act"] = """{"action":"answer","text":"t"}""",
        ["/sindri/instructions"] = """{"text":"t","board":"brd-none"}""",
        ["/sindri/linear/issues"] = """{"clientId":"00000000-0000-4000-8000-000000000001","team":"ENG","title":"t"}""",
        ["/sindri/linear/issues/{}/change"] = """{"opened":{"title":"a"},"set":{"title":"b"}}""",
        ["/sindri/linear/issues/{}/comments"] = """{"clientId":"00000000-0000-4000-8000-000000000001","body":"b"}""",
        ["/sindri/linear/projects"] = """{"clientId":"00000000-0000-4000-8000-000000000001","name":"n","teams":["ENG"]}""",
        ["/sindri/linear/projects/{}/change"] = """{"opened":{"name":"a"},"set":{"name":"b"}}""",
        ["/sindri/linear/projects/{}/updates"] = """{"clientId":"00000000-0000-4000-8000-000000000001","health":"onTrack","body":"b"}""",
        ["/sindri/linear/triage/{}/act"] = """{"action":"accept","clientId":"00000000-0000-4000-8000-000000000001"}""",
        ["/sindri/linear/triage/on-call"] = """{"enabled":false}""",
        ["/sindri/mate/asks/{}/answer"] = """{"answer":"ok"}""",
        ["/sindri/projects"] = """{"name":"RemoteRouteProject"}""",
        ["/sindri/projects/{}/change"] = """{"version":1,"notes":"n"}""",
        ["/sindri/projects/{}/detach"] = """{"version":1}""",
        ["/sindri/projects/hide"] = """{"linear":"linear:project/00000000-0000-4000-8000-000000000001","hidden":true,"version":0}""",
        ["/sindri/reviews/login"] = """{"login":"octocat"}""",
        ["/sindri/reviews/{}/{}/{}/comment"] = """{"head":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","path":"a.cs","line":1,"text":"t","finding":"f"}""",
        ["/sindri/reviews/{}/{}/{}/fix"] = """{"kind":"check","text":"t","head":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","sourceId":"ci-1"}""",
        ["/sindri/reviews/{}/{}/{}/submit"] = """{"expectedHead":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","verdict":"approve","body":""}""",
        ["/sindri/sessions/{}/{}/messages"] = """{"id":"0193f000-0000-7000-8000-000000000001","text":"t","conversation":"c"}""",   // to a session that doesn't exist
        ["/sindri/workflow-runs/{}/nodes/{}/answer"] = """{"text":"t"}""",
        ["/app/push"] = $$"""{"token":"{{new string('a', 64)}}","environment":"sandbox"}""",
    };

    // The ids those posts accept in their path, percent-encoded. Every other route gets "x".
    private static readonly Dictionary<string, string[]> _ids = new(StringComparer.Ordinal)
    {
        ["/sindri/board-cards/{}/proof/accept-baseline"] = ["crd_00000000000000000000000000000001"],
        ["/sindri/decisions/{}"] = ["DEC-00000000000000000000000000000009"],
        ["/sindri/home/rows/{}/act"] = ["gh%3Apr%3Ao%2Fr%231"],
        ["/sindri/linear/issues/{}/change"] = ["ENG-1"],
        ["/sindri/linear/issues/{}/comments"] = ["ENG-1"],
        ["/sindri/linear/projects/{}/change"] = ["00000000-0000-4000-8000-000000000002"],
        ["/sindri/linear/projects/{}/updates"] = ["00000000-0000-4000-8000-000000000002"],
        ["/sindri/linear/triage/{}/act"] = ["ENG-1"],
        ["/sindri/mate/asks/{}/answer"] = ["0193f000-0001-7000-8000-000000000001"],
        ["/sindri/projects/{}/change"] = ["prj_00000000000000000000000001"],
        ["/sindri/projects/{}/detach"] = ["prj_00000000000000000000000001"],
        ["/sindri/reviews/{}/{}/{}/comment"] = ["o", "r", "1"],
        ["/sindri/reviews/{}/{}/{}/fix"] = ["o", "r", "1"],
        ["/sindri/reviews/{}/{}/{}/submit"] = ["o", "r", "1"],
        ["/sindri/sessions/{}/{}/messages"] = ["claude-code", "00000000-0000-0000-0000-000000000000"],   // no agent makes an all-zero id, so no real chat is reached
        ["/sindri/workflow-runs/{}/nodes/{}/answer"] = ["nightly%403%3A12", "ask"],
    };

    // Posts that still answer 400 here, so this test doesn't prove that their owner check lets a device through.
    private static readonly (string Route, string Reason)[] _answer400First =
    [
        ("POST /sindri/boards/cards/{}/reply/release", "reply_not_active: no send with that id"),   // no such send is a 400 for every caller; CardReplyServiceTests.Release proves a paired phone may release one
    ];

    private readonly RouteEndpoint[] _mapped = [.. host.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .Where(static e => e.RoutePattern.RawText?.StartsWith("/sindri/test/", StringComparison.Ordinal) != true)];

    [Fact]
    public void The_routes_open_to_a_paired_device_match_the_golden_list()
    {
        var routes = host.App.Services.GetRequiredService<RemoteRoutes>();

        var open = _mapped.SelectMany(e => Methods(e).Where(m => routes.Allows(e, m)).Select(m => m + " " + RemoteScope.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

        Golden.Match(string.Join('\n', open) + "\n", typeof(RemoteRoutesTests).Assembly, "Golden/Remote/allowed-routes.txt", Normalization.None);
    }

    // why: RemoteAllowed opens a route past the reviewed list; only the test host's own routes carry it
    [Fact]
    public void No_product_route_opens_itself_past_the_list() =>
        Assert.DoesNotContain(_mapped, static e => e.Metadata.GetMetadata<RemoteAllowed>() is not null);

    [Fact]
    public void Every_listed_read_is_a_route_the_host_maps()
    {
        var gets = _mapped.Where(static e => Methods(e).Contains("GET", StringComparer.Ordinal)).Select(static e => RemoteScope.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty)).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(RemoteScope.Reads, read => !gets.Contains(read));
    }

    // why: a route marked open skips the credential and the allow list, so the list above never sees it
    [Fact]
    public void Only_the_page_and_the_pairing_exchange_are_open_without_a_credential()
    {
        var open = _mapped.Where(static e => e.Metadata.GetMetadata<RemoteOpen>() is not null)
            .Select(static e => RemoteScope.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty)).Order(StringComparer.Ordinal);

        Assert.Equal(["/app", "/app/pair", "/app/{}"], open, StringComparer.Ordinal);
    }

    // Routes that touch real processes/CLIs on this machine are not called in the sweep below.
    private static readonly string[] _skipped =
    [
        "GET /sindri/agent-choices",   // probes real agent CLIs on this machine for up to 10 s; ListAgentChoicesService has no caller check beyond RemoteScope
        "POST /sindri/mate/restart",   // it starts an agent on this machine; RemoteMateTests calls it on fakes
        "POST /sindri/mate/switch",   // it starts an agent on this machine; SwitchMateTests calls it on fakes
        "GET /sindri/mate/messages",   // this host sees the sessions of this machine, so it would read a real Mate's chat; RemoteMateChatTests calls both on fakes
        "POST /sindri/mate/messages",
        "POST /sindri/sessions",   // it starts an agent on this machine; RemoteStartSessionTests calls it on fakes
        "POST /app/pair",   // the pairing exchange: its caller has no device yet, and a wrong code is a 403 by design
        "POST /sindri/rex/focus",   // it brings a real window of this machine to the front
        "POST /sindri/boards/{}/wall",   // it rearranges the real windows of this machine
    ];

    // A route on the list whose own service refuses a paired device is a dead route: the phone gets 403 for something the list promises.
    [Theory(Timeout = 60_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_listed_route_refuses_a_paired_device(bool reads)
    {
        Assert.Equal(System.Net.HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();
        var listed = (await File.ReadAllTextAsync(Golden.SourcePath(typeof(RemoteRoutesTests).Assembly, "Golden/Remote/allowed-routes.txt"), TestContext.Current.CancellationToken))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Except(_skipped, StringComparer.Ordinal).ToList();
        var refused = new List<string>();
        var notRun = new List<string>();
        var unproven = new List<(string Route, string Body)>();

        Assert.True(listed.Count > 40);
        var batch = listed.Where(route => route.StartsWith("GET ", StringComparison.Ordinal) == reads).ToList();
        Assert.NotEmpty(batch);
        foreach (var route in batch)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(route);
            var (method, pattern) = (route.Split(' ')[0], route.Split(' ')[1]);
            using var request = new HttpRequestMessage(new HttpMethod(method), Path(pattern));
            request.Headers.Add("Authorization", "Bearer " + credential);
            request.Content = method == "GET" ? null : new StringContent(_bodies.GetValueOrDefault(pattern, "{}"), System.Text.Encoding.UTF8, "application/json");
            using var answer = await host.Remote.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);   // the event stream never ends, so only the headers are read
            if (answer.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
            {
                refused.Add(route);
            }
            else if (answer.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)   // why: a command whose views are behind is refused before its service runs, so its owner check said nothing
            {
                notRun.Add(route + " " + await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }
            else if (answer.StatusCode == System.Net.HttpStatusCode.BadRequest && method == "POST")
            {
                unproven.Add((route, await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
            }
        }

        Assert.Empty(refused);
        Assert.True(notRun.Count == 0, string.Join('\n', notRun));
        if (!reads)
        {
            OnlyTheKnown400s(unproven);
        }
    }

    private static void OnlyTheKnown400s(List<(string Route, string Body)> unproven)
    {
        Assert.True(_answer400First.Select(static e => e.Route).SequenceEqual(unproven.Select(static u => u.Route), StringComparer.Ordinal), string.Join('\n', unproven));
        Assert.All(_answer400First.Zip(unproven), static pair => Assert.Contains(pair.First.Reason, pair.Second.Body, StringComparison.Ordinal));
    }

    // A device may read where the Linear connection stands; connecting an account happens on the computer.
    [Theory]
    [InlineData("POST", "/sindri/linear/connection")]
    [InlineData("POST", "/sindri/linear/connection/teams")]
    [InlineData("DELETE", "/sindri/linear/connection/write")]
    public async Task Every_change_to_the_linear_connection_refuses_a_paired_device(string method, string path)
    {
        Assert.Equal(System.Net.HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = method == "POST" ? new StringContent("{}", System.Text.Encoding.UTF8, "application/json") : null };
        request.Headers.Add("Authorization", "Bearer " + credential);

        using var answer = await host.Remote.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Contains("SND-AUTH-002", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public void Remote_admin_the_profile_the_ledger_and_mcp_are_not_on_the_list()
    {
        var routes = host.App.Services.GetRequiredService<RemoteRoutes>();
        string[] closed = ["/sindri/remote", "/sindri/profile", "/sindri/ledger", "/sindri/mcp", "/sindri/connections", "/sindri/setup", "/sindri/stop", "/sindri/restart"];

        var open = _mapped.Where(e => closed.Any(prefix => (e.RoutePattern.RawText ?? string.Empty).StartsWith(prefix, StringComparison.Ordinal))
            && Methods(e).Any(m => routes.Allows(e, m))).Select(static e => e.RoutePattern.RawText);

        Assert.Empty(open);
    }

    private static string Path(string pattern)
    {
        var parts = pattern.Split("{}");
        var ids = _ids.GetValueOrDefault(pattern, []);
        return string.Concat(parts.Select((part, at) => at == parts.Length - 1 ? part : part + (at < ids.Length ? ids[at] : "x")));
    }

    private static string[] Methods(RouteEndpoint endpoint) => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } named ? [.. named] : _methods;
}
