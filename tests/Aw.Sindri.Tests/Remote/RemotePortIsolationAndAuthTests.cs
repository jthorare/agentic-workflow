using Aw.Sindri.Contracts.Routes;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The remote port's gate, end to end on a real listener (REQ-12, REQ-13; issue 5561: plain loopback http behind an ssh tunnel). The paired device's
/// credential is the only identity there: no header names a caller, every route but the page and the pairing exchange needs a live credential, and remote
/// admin, the profile and MCP stay closed to it.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemotePortIsolationAndAuthTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private const string Todo = """{"text":"from the phone"}""";

    // why: the call a lost phone started can hold the command gate; the revoke that cuts that phone off must not queue behind it
    [Fact(Timeout = 60_000)]
    public async Task A_revoke_answers_while_another_command_holds_the_gate_and_the_device_is_refused_after_it()
    {
        var ct = TestContext.Current.CancellationToken;
        _ = await host.On();
        var (id, credential) = await host.Device("lost phone");
        var gate = host.App.Services.GetRequiredService<CommandGateLock>();
        Assert.True(await gate.Enter(TimeProvider.System, ct));
        try
        {
            var revoked = await host.Revoke(id);
            var next = await host.Remote.Ask(CallerRequests.Get("/app/session", RemoteHost.Bearer(credential)));

            Assert.Equal(HttpStatusCode.OK, revoked.Status);
            Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (next.Status, next.Code));
        }
        finally
        {
            gate.Exit();
        }
    }

    [Fact]
    public async Task The_page_is_served_before_pairing_with_its_content_policy_and_no_cookie()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var ct = TestContext.Current.CancellationToken;

        using var page = await host.Remote.GetAsync("/app", ct);
        using var script = await host.Remote.GetAsync("/app/app.js", ct);
        using var terminal = await host.Remote.GetAsync("/app/terminal.js", ct);
        var missing = await host.Remote.Ask(CallerRequests.Get("/app/nope.js"));

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType?.ToString());
        Assert.Contains("script-src 'self'", string.Join(';', page.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.Equal("nosniff", string.Join(';', page.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", string.Join(';', page.Headers.GetValues("X-Frame-Options")));
        Assert.False(page.Headers.Contains("Set-Cookie"));
        Assert.Equal("text/javascript; charset=utf-8", script.Content.Headers.ContentType?.ToString());
        Assert.Equal((HttpStatusCode.OK, "text/javascript; charset=utf-8"), (terminal.StatusCode, terminal.Content.Headers.ContentType?.ToString()));
        Assert.Equal((HttpStatusCode.NotFound, "SND-REMOTE-008"), (missing.Status, missing.Code));
    }

    [Theory]
    [InlineData("/sindri/status")]
    [InlineData("/sindri/boards")]
    [InlineData("/sindri/events")]
    [InlineData("/app/session")]
    [InlineData("/sindri/no-such-route")]
    public async Task Every_other_route_needs_a_credential(string path)
    {
        _ = await host.On();

        var none = await host.Remote.Ask(CallerRequests.Get(path));
        var unknown = await host.Remote.Ask(CallerRequests.Get(path, RemoteHost.Bearer("not-a-credential")));

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (none.Status, none.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (unknown.Status, unknown.Code));
    }

    [Fact]
    public async Task The_human_headers_and_the_human_token_are_worth_nothing_on_the_remote_port()
    {
        _ = await host.On();

        var read = await host.Remote.Ask(CallerRequests.Get("/sindri/status", CallerRequests.Human(host.Token.Value)));
        var write = await host.Remote.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, CallerRequests.Human(host.Token.Value)));
        var session = await host.Remote.Ask(CallerRequests.Get("/sindri/status", ("X-Sindri-Caller", "session"), ("X-Sindri-Repo", "aw")));

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (read.Status, read.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (write.Status, write.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (session.Status, session.Code));
    }

    [Fact]
    public async Task A_paired_device_reads_with_a_bearer_and_the_human_headers_it_adds_change_nothing()
    {
        _ = await host.On();
        var (id, credential) = await host.Device();

        var status = await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)));
        var session = await host.Remote.Ask(CallerRequests.Get("/app/session", RemoteHost.Bearer(credential)));
        var admin = await host.Remote.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, [.. RemoteHost.Bearer(credential), .. CallerRequests.Human(host.Token.Value)]));

        Assert.Equal(HttpStatusCode.OK, status.Status);
        Assert.Equal(id.Value, JsonDocument.Parse(session.Body).RootElement.GetProperty("deviceId").GetString());
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (admin.Status, admin.Code));
    }

    // why: no caller header means a session on Sindri's own port, and a session may save keys; here only the device's credential and the allow list count
    [Fact]
    public async Task Saving_a_Linear_key_is_refused_without_a_credential_and_to_a_paired_device()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        const string body = """{"readKey":"made-up-value"}""";

        var none = await host.Remote.Ask(CallerRequests.Post("/sindri/linear/connection", body));
        var paired = await host.Remote.Ask(CallerRequests.Post("/sindri/linear/connection", body, RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (none.Status, none.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (paired.Status, paired.Code));
    }

    [Theory]
    [InlineData("GET", "/sindri/remote")]
    [InlineData("POST", "/sindri/remote/on")]
    [InlineData("POST", "/sindri/remote/off")]
    [InlineData("POST", "/sindri/remote/pair-codes")]
    [InlineData("POST", "/sindri/remote/devices/dev_00000000000000000000000000000001/revoke")]
    [InlineData("GET", "/sindri/profile")]
    [InlineData("POST", "/sindri/mcp")]
    [InlineData("GET", "/sindri/ledger")]
    [InlineData("GET", "/sindri/connections")]
    public async Task A_paired_device_is_refused_remote_admin_the_profile_mcp_and_the_ledger(string method, string path)
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var answer = await host.Remote.Ask(method == "GET" ? CallerRequests.Get(path, RemoteHost.Bearer(credential)) : CallerRequests.Post(path, "{}", RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, answer.Code));
    }

    [Fact]
    public async Task A_route_nobody_marked_is_refused_and_a_marked_one_answers()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var stop = await host.Remote.Ask(CallerRequests.Post("/sindri/stop", json: null, RemoteHost.Bearer(credential)));
        var unmarked = await host.Remote.Ask(CallerRequests.Get("/sindri/test/unmarked", RemoteHost.Bearer(credential)));
        var noRoute = await host.Remote.Ask(CallerRequests.Get("/sindri/no-such-route", RemoteHost.Bearer(credential)));
        var marked = await host.Remote.Ask(CallerRequests.Post("/sindri/test/write", Todo, RemoteHost.Bearer(credential)));
        var asOwner = await host.Owner.Ask(CallerRequests.Get("/sindri/test/unmarked", CallerRequests.Human(host.Token.Value)));
        var still = await host.Owner.Ask(CallerRequests.Get("/sindri/status", CallerRequests.Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (stop.Status, stop.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (unmarked.Status, unmarked.Code));   // a route added later is closed until someone lists it
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (noRoute.Status, noRoute.Code));
        Assert.Equal(HttpStatusCode.OK, marked.Status);
        Assert.Equal(HttpStatusCode.OK, asOwner.Status);   // the list is the remote port's only
        Assert.Equal(HttpStatusCode.OK, still.Status);
    }

    [Fact]
    public async Task The_apps_token_header_carries_the_device_credential_and_the_readiness_answer_names_only_the_install()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var asApp = await host.Remote.Ask(CallerRequests.Get("/sindri/ping", ("X-Sindri-Token", credential), ("X-Sindri-Caller", "human"), ("X-Sindri-Client", "ui")));
        var wrong = await host.Remote.Ask(CallerRequests.Get("/sindri/ping", ("X-Sindri-Token", "not-a-credential")));
        var ready = await host.Remote.Ask(CallerRequests.Get("/app/ready"));

        Assert.Equal(HttpStatusCode.OK, asApp.Status);
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (wrong.Status, wrong.Code));
        Assert.Equal(HttpStatusCode.OK, ready.Status);
        Assert.Equal($$"""{"service":"sindri-remote","installId":"{{host.InstallId}}"}""", ready.Body);
        Assert.Matches("^[0-9a-f]{32}$", host.InstallId);
    }

    [Theory]
    [InlineData("attacker.example")]
    [InlineData("127.0.0.1.attacker.example:7411")]
    [InlineData("192.168.1.20:7411")]
    public async Task A_host_header_that_is_not_loopback_is_refused_before_anything_else(string hostHeader)
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        var request = CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential));
        request.Headers.Host = hostHeader;

        var answer = await host.Remote.Ask(request);

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
    }

    [Fact]
    public async Task The_tunnels_local_port_may_differ_from_the_remote_port()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        var read = CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential));
        read.Headers.Host = "127.0.0.1:18494";
        var write = CallerRequests.Post("/sindri/test/write", Todo, [.. RemoteHost.Bearer(credential), ("Origin", "http://127.0.0.1:18494")]);
        write.Headers.Host = "127.0.0.1:18494";

        var readAnswer = await host.Remote.Ask(read);
        var writeAnswer = await host.Remote.Ask(write);

        Assert.Equal(HttpStatusCode.OK, readAnswer.Status);
        Assert.Equal(HttpStatusCode.OK, writeAnswer.Status);
    }

    [Theory]
    [InlineData("Origin", "http://127.0.0.1:3000")]
    [InlineData("Origin", "http://localhost:3000")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    public async Task Another_pages_request_is_refused_even_with_a_right_credential(string header, string value)
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var read = await host.Remote.Ask(CallerRequests.Get("/sindri/status", [.. RemoteHost.Bearer(credential), (header, value)]));
        var write = await host.Remote.Ask(CallerRequests.Post("/sindri/test/write", Todo, [.. RemoteHost.Bearer(credential), (header, value)]));
        var page = await host.Remote.Ask(CallerRequests.Get("/app", (header, value)));
        var pair = await host.Remote.Ask(CallerRequests.Post("/app/pair", """{"code":"x"}""", (header, value), (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue)));

        Assert.All((Answer[])[read, write, page, pair], static answer => Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-003"), (answer.Status, answer.Code)));
    }

    // An Origin that isn't loopback at all meets Sindri's own loopback guard, which runs before the remote gate on every port: the same 403, with no body.
    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("null")]
    public async Task A_page_from_the_network_is_refused_by_the_loopback_guard_even_with_a_right_credential(string origin)
    {
        _ = await host.On();
        var (_, credential) = await host.Device();

        var read = await host.Remote.Ask(CallerRequests.Get("/sindri/status", [.. RemoteHost.Bearer(credential), ("Origin", origin)]));
        var write = await host.Remote.Ask(CallerRequests.Post("/sindri/test/write", Todo, [.. RemoteHost.Bearer(credential), ("Origin", origin)]));
        var page = await host.Remote.Ask(CallerRequests.Get("/app", ("Origin", origin)));

        Assert.All((Answer[])[read, write, page], static answer => Assert.Equal((HttpStatusCode.Forbidden, string.Empty), (answer.Status, answer.Body)));
    }

    [Fact]
    public async Task A_cookie_is_never_a_credential_and_the_port_sets_none()
    {
        _ = await host.On();
        var (_, credential) = await host.Device();
        var ct = TestContext.Current.CancellationToken;

        var asCookie = await host.Remote.Ask(CallerRequests.Get("/sindri/status", ("Cookie", "sindri_device=" + credential), ("Origin", host.RemoteOrigin)));
        using var paired = await host.Remote.SendAsync(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code = await host.MintCode() }), host.Page()), ct);
        using var page = await host.Remote.GetAsync("/app", ct);

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (asCookie.Status, asCookie.Code));   // a cookie would go to every port of 127.0.0.1 on the client
        Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
        Assert.False(paired.Headers.Contains("Set-Cookie"));
        Assert.False(page.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task On_sindris_own_port_there_is_no_page_and_no_pairing()
    {
        _ = await host.On();
        var code = await host.MintCode();

        var page = await host.Owner.Ask(CallerRequests.Get("/app", CallerRequests.Human(host.Token.Value)));
        var session = await host.Owner.Ask(CallerRequests.Get("/app/session", CallerRequests.Human(host.Token.Value)));
        var pair = await host.Owner.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code, name = "own-port probe" }),
            [.. CallerRequests.Human(host.Token.Value), (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue)]));
        var devices = await host.Owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.NotFound, "SND-REMOTE-008"), (page.Status, page.Code));
        Assert.Equal((HttpStatusCode.NotFound, "SND-REMOTE-008"), (session.Status, session.Code));
        Assert.Equal((HttpStatusCode.NotFound, "SND-REMOTE-008"), (pair.Status, pair.Code));
        Assert.DoesNotContain("own-port probe", devices.Body, StringComparison.Ordinal);   // the code wasn't consumed
    }

    [Fact]
    public async Task The_owners_status_names_the_ssh_tunnel_and_lists_devices_without_a_credential()
    {
        _ = await host.On();
        var (id, credential) = await host.Device("status phone");

        var status = await host.Owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(host.Token.Value)));
        var session = await host.Owner.Ask(CallerRequests.Get("/sindri/remote", ("X-Sindri-Caller", "session"), ("X-Sindri-Repo", "aw"), (SindriHeaders.Token, host.Token.Value)));
        var sandboxed = await host.Owner.Ask(CallerRequests.Get("/sindri/remote", ("X-Sindri-Caller", "session"), ("X-Sindri-Repo", "aw")));

        var root = JsonDocument.Parse(status.Body).RootElement;
        Assert.Equal((true, true, host.RemotePort), (root.GetProperty("enabled").GetBoolean(), root.GetProperty("listening").GetBoolean(), root.GetProperty("remotePort").GetInt32()));
        Assert.Equal((true, host.InstallId), (root.GetProperty("running").GetBoolean(), root.GetProperty("installId").GetString()));
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"ssh -N -L {host.RemotePort}:127.0.0.1:{host.RemotePort} "), root.GetProperty("tunnel").GetString(), StringComparison.Ordinal);
        Assert.Equal(host.RemoteOrigin + "/app", root.GetProperty("url").GetString());
        Assert.Contains(id.Value, status.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(credential, status.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(RemoteSecrets.Hash(credential), status.Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, session.Status);   // an unsandboxed session may read it too, and still sees no credential
        Assert.Equal("SND-AUTH-002", sandboxed.Code);
        Assert.DoesNotContain(credential, session.Body, StringComparison.Ordinal);
    }
}
