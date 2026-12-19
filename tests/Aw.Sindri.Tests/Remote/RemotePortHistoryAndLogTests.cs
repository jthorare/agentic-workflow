using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Two promises of the remote port (issue 5561). A port that was ever the remote one never takes the human's headers, after it closed or moved too: Kestrel may hold the old
/// one for some seconds. And no log line holds a pair code, a credential, a socket ticket or a cookie.
/// </summary>
[Lane(TestLane.Integration)]
public sealed partial class RemotePortHistoryAndLogTests
{
    private const string ArrivedOn = "X-Test-Arrived-On";
    private static readonly HumanToken _token = new("token-of-this-start");

    [Fact]
    public async Task Every_port_that_was_ever_the_remote_one_refuses_an_unpaired_caller_with_the_human_token()
    {
        using var home = new TempHome();
        var (first, taken) = (FreePort(), true);
        await using var app = await Moving(home, first, () => taken);
        using var owner = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };

        var fallback = await Turn(owner, "on");   // the first port is taken, so a free one serves
        _ = await Turn(owner, "off");
        var whileOff = await Ask(owner, fallback);
        taken = false;
        var back = await Turn(owner, "on");       // and now the first one
        var onOld = await Ask(owner, fallback);
        var onNew = await Ask(owner, back);
        var mintOnOld = await owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, [.. CallerRequests.Human(_token.Value), (ArrivedOn, fallback.ToString(CultureInfo.InvariantCulture))]));
        var onSindris = await owner.Ask(CallerRequests.Get("/sindri/status", CallerRequests.Human(_token.Value)));

        Assert.NotEqual(first, fallback);
        Assert.Equal(first, back);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-REMOTE-004"), (whileOff.Status, whileOff.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (onOld.Status, onOld.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (onNew.Status, onNew.Code));
        Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (mintOnOld.Status, mintOnOld.Code));
        Assert.Equal(HttpStatusCode.OK, onSindris.Status);
    }

    /// <summary>
    /// The whole route table, asked by a caller that isn't paired and sends the human's token, on the port that is open now and on the one before it. The open routes
    /// are a reviewed list: 'Golden/Remote/unpaired-routes.txt'. On macOS this is the only barrier between an Antigravity session and the remote port (its sandbox opens localhost).
    /// </summary>
    [Fact]
    public async Task An_unpaired_caller_gets_nothing_but_the_listed_open_routes_on_the_current_and_the_former_remote_port()
    {
        using var home = new TempHome();
        var (first, taken) = (FreePort(), true);
        await using var app = await Moving(home, first, () => taken);
        using var owner = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };
        var former = await Turn(owner, "on");
        _ = await Turn(owner, "off");
        taken = false;
        var current = await Turn(owner, "on");
        Assert.NotEqual(former, current);
        var routes = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } named ? named : ["GET", "POST", "DELETE"])
                .Select(m => (Method: m, Route: "/" + (e.RoutePattern.RawText ?? string.Empty).TrimStart('/'), Open: e.Metadata.GetMetadata<RemoteOpen>() is not null)))
            .Distinct().ToList();

        Golden.Match(string.Join('\n', routes.Where(static r => r.Open).Select(static r => r.Method + " " + r.Route).Order(StringComparer.Ordinal)) + "\n",
            typeof(RemotePortHistoryAndLogTests).Assembly, "Golden/Remote/unpaired-routes.txt", Normalization.None);
        List<string> answered = [];
        foreach (var (method, route, _) in routes.Where(static r => !r.Open))
        {
            foreach (var port in (int[])[current, former])
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), Parameter.Replace(route, "1"));
                foreach (var (name, value) in ((string, string)[])[.. CallerRequests.Human(_token.Value), (ArrivedOn, port.ToString(CultureInfo.InvariantCulture))])
                {
                    request.Headers.Add(name, value);
                }

                var answer = await owner.Ask(request);
                if ((answer.Status, answer.Code) != (HttpStatusCode.Unauthorized, "SND-REMOTE-001"))
                {
                    answered.Add($"{method} {route} on the {(port == current ? "current" : "former")} port: {answer.Status} {answer.Code}");
                }
            }
        }

        Assert.True(routes.Count > 200, "the route table is the whole host's");
        Assert.Empty(answered);
    }

    [Fact]
    public async Task No_log_line_holds_a_code_a_credential_a_ticket_or_a_cookie()
    {
        using var home = new TempHome();
        using var logs = new ListLoggerFactory();
        var port = FreePort();
        await using var app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => home.Path, RemotePorts.Variable => port.ToString(CultureInfo.InvariantCulture), _ => null }, _token,
            more: services => services.AddSingleton<ILoggerFactory>(logs));
        using var owner = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };
        using var remote = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")), Timeout = TimeSpan.FromSeconds(15) };
        (string Name, string Value) marker = (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue);
        _ = await Turn(owner, "on");

        var code = Text(await owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, CallerRequests.Human(_token.Value))), "code");
        var credential = Text(await remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code, name = "phone" }), marker)), "token");
        const string Wrong = "ZZZZZ-ZZZZZ-ZZZZZ-ZZZZZ-ZZZZZZ";
        const string Cookie = "sindri_device=a-cookie-canary-41c7";
        const string Unknown = "an-unknown-credential-canary-93d2";
        var wrong = await remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code = Wrong }), marker));
        var read = await remote.Ask(CallerRequests.Get("/sindri/status", [.. RemoteHost.Bearer(credential), ("Cookie", Cookie)]));
        var unknown = await remote.Ask(CallerRequests.Get("/sindri/status", [.. RemoteHost.Bearer(Unknown), ("Cookie", Cookie)]));
        var closedRoute = await remote.Ask(CallerRequests.Get("/sindri/profile", RemoteHost.Bearer(credential)));
        var ticket = Text(await remote.Ask(CallerRequests.Post("/app/ticket", """{"path":"/sindri/sessions/claude-code/abc/terminal"}""", RemoteHost.Bearer(credential))), "ticket");
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(RemoteRequestRules.SocketProtocol);
        socket.Options.AddSubProtocol(RemoteRequestRules.TicketProtocolPrefix + ticket);
        _ = await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{port}/sindri/sessions/claude-code/other/terminal")), TestContext.Current.CancellationToken));

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (wrong.Status, read.Status, unknown.Status, closedRoute.Status));
        var lines = string.Join('\n', logs.Logger.Lines.Concat(logs.Logger.Exceptions.Select(static e => e.ToString())));
        Assert.Contains("SND-REMOTE-001 remote GET /sindri/status refused with 401", lines, StringComparison.Ordinal);   // the log is the one these calls wrote to
        Assert.All((string[])[code, code.Replace("-", string.Empty, StringComparison.Ordinal), credential, RemoteSecrets.Hash(credential), ticket, Wrong, "a-cookie-canary-41c7", Unknown, _token.Value],
            secret => Assert.DoesNotContain(secret, lines, StringComparison.Ordinal));
    }

    // A host whose remote port is 'first', or a free one while 'first' is taken, and where a request can say which local port it came in on.
    private static Task<WebApplication> Moving(TempHome home, int first, Func<bool> taken) => CallerHost.Start(n => n == "AW_SINDRI_HOME" ? home.Path : null, _token, more: services => services
        .AddSingleton<IStartupFilter>(new ArrivedOnFilter())
        .AddSingleton<IRemoteListener>(sp => new RemoteListener(sp.GetRequiredService<RemoteEndpointSource>(), sp, sp.GetRequiredService<TimeProvider>(),
            new RemoteListenerOptions(first, Named: false, Taken: _ => taken()))));

    // Runs 'sindri remote on' or 'off' as the owner and answers the remote port the answer names.
    private static async Task<int> Turn(HttpClient owner, string way)
    {
        var answer = await owner.Ask(CallerRequests.Post("/sindri/remote/" + way, json: null, CallerRequests.Human(_token.Value)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        return JsonDocument.Parse(answer.Body).RootElement.GetProperty("remotePort").GetInt32();
    }

    private static Task<Answer> Ask(HttpClient owner, int arrivedOn) =>
        owner.Ask(CallerRequests.Get("/sindri/status", [.. CallerRequests.Human(_token.Value), (ArrivedOn, arrivedOn.ToString(CultureInfo.InvariantCulture))]));

    private static string Text(Answer answer, string property) =>
        JsonDocument.Parse(answer.Body).RootElement.GetProperty(property).GetString() ?? throw new InvalidOperationException("no " + property + " in the answer");

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Parameter { get; }

    // Stands in for a connection Kestrel still holds on an old remote port: the request says which local port it came in on, before any of the pipeline runs.
    private sealed class ArrivedOnFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            _ = app.Use(static (context, rest) =>
            {
                if (context.Request.Headers.TryGetValue(ArrivedOn, out var port))
                {
                    context.Connection.LocalPort = int.Parse(port.ToString(), CultureInfo.InvariantCulture);
                }

                return rest(context);
            });
            next(app);
        };
    }
}
