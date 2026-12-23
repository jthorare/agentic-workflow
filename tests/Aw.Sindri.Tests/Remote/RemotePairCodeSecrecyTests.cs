using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Mcp;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Workflow.Cli;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// A pair code is only in the answer to whoever minted it (issue 5561): not on the event stream, not in the ledger or its files, and no MCP tool reaches it.
/// A session may mint one (<see cref="RemoteSessionTests"/>); <see cref="RemotePortHistoryAndLogTests"/> covers the logs.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemotePairCodeSecrecyTests(PlainMcpHost plain) : IClassFixture<PlainMcpHost>
{
    private static readonly (string Name, string Value)[] _session = [(SindriHeaders.Caller, "session"), (SindriHeaders.Repo, "alpha")];

    [Fact(Timeout = 60_000)]
    public async Task A_code_a_session_minted_reaches_neither_the_event_stream_nor_the_ledger()
    {
        var ct = TestContext.Current.CancellationToken;
        var host = plain.Host;
        await using var stream = await EventStreamClient.Open(host, "/sindri/events", _session);

        var token = host.Services.GetRequiredService<HeldHumanToken>().Current!;   // a session outside a sandbox reads it and sends it beside a mint
        var minted = await host.Http.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, [.. _session, (SindriHeaders.Token, token.Value)]));
        Assert.Equal(HttpStatusCode.OK, minted.Status);
        var code = JsonDocument.Parse(minted.Body).RootElement.GetProperty("code").GetString() ?? string.Empty;
        var marker = new DateTimeOffset(2099, 12, 31, 0, 0, 0, TimeSpan.Zero);
        await ViewScenarios.Append(host, "service.heartbeat", new Heartbeat(marker, marker), "service.heartbeat:after-the-code", ct);   // a later public event: whatever the stream says about the code comes before it
        var streamed = new StringBuilder();
        while (!streamed.ToString().Contains("2099-12-31", StringComparison.Ordinal))
        {
            _ = streamed.AppendLine(await stream.Line().WaitAsync(ct) ?? throw new InvalidOperationException("the stream ended before the event"));
        }

        var ledger = await host.Http.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", _session));
        var files = string.Concat(Directory.GetFiles(host.Home, "ledger.db*").Select(static f =>
        {
            using var file = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(file, Encoding.Latin1);
            return reader.ReadToEnd();
        }));

        Assert.Equal(30, code.Length);   // 26 characters and four dashes: the canary is the real thing
        Assert.Contains("MintPairCode", ledger.Body, StringComparison.Ordinal);
        Assert.Contains(RemoteSecrets.Hash(RemoteSecrets.NormalizeCode(code) ?? string.Empty), files, StringComparison.Ordinal);   // the files searched are the ones the code's hash went to
        Assert.All((string[])[code, code.Replace("-", string.Empty, StringComparison.Ordinal)], secret =>
        {
            Assert.DoesNotContain(secret, streamed.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(secret, ledger.Body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(secret, files, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact(Timeout = 60_000)]
    public async Task No_mcp_tool_reaches_remote_access_or_pair_codes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(plain.Host, "alpha", ct);

        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);

        Assert.Contains(tools, static t => t.Name == "sindri_status");   // the list is the real one
        Assert.DoesNotContain(tools, static t => (t.Name + " " + t.Description + " " + t.JsonSchema.GetRawText()) is var all
            && (all.Contains("pair code", StringComparison.OrdinalIgnoreCase) || all.Contains("sindri remote", StringComparison.OrdinalIgnoreCase) || all.Contains("/sindri/remote", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(tools, static t => t.Name.Contains("remote", StringComparison.Ordinal) || t.Name.Contains("pair", StringComparison.Ordinal));
    }

    // why: the CLI of a session Sindri started calls as a session (no human token), and every remote verb takes that
    [Theory(Timeout = 60_000)]
    [InlineData("pair")]
    [InlineData("status")]
    [InlineData("on")]
    [InlineData("off")]
    public async Task The_cli_of_a_session_sindri_started_runs_every_remote_verb(string verb)
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        await using var app = await CliHost.Started(home, ct);
        var asSession = await Run(app.Services, verb, ct);
        await app.StopAsync(ct);

        Assert.DoesNotContain("SND-AUTH-002", asSession.Error, StringComparison.Ordinal);
        Assert.NotEmpty(asSession.Out);
    }

    // why: the token the CLI sends beside a mint is the owner's; it is the marker here: nothing the call leaves behind may carry it
    [Fact(Timeout = 60_000)]
    public async Task The_token_a_mint_carries_is_in_no_output_log_ledger_or_refusal()
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        using var logs = new ListLoggerFactory();
        await using var app = await CliHost.Started(home, ct, services: s => s.AddSingleton<ILoggerFactory>(logs));
        var token = app.Services.GetRequiredService<HeldHumanToken>().Current!;

        var minted = await Run(app.Services, "pair", ct);
        var files = string.Concat(Directory.GetFiles(home.Path, "ledger.db*").Select(static f =>
        {
            using var file = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(file, Encoding.Latin1);
            return reader.ReadToEnd();
        }));
        await app.StopAsync(ct);

        Assert.Equal(0, minted.Exit);
        var lines = string.Join('\n', logs.Logger.Lines.Concat(logs.Logger.Exceptions.Select(static e => e.ToString())));
        Assert.All((string[])[minted.Out, minted.Error, files, lines], text => Assert.DoesNotContain(token.Value, text, StringComparison.Ordinal));
    }

    private static async Task<(int Exit, string Out, string Error)> Run(IServiceProvider services, string verb, CancellationToken ct)
    {
        using var stdout = new StringWriter();
        using var error = new StringWriter();
        using var client = new ControlPlaneClient(services.GetRequiredService<IControlPlaneProbe>(), SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: false, Prover: false, OneOff: true), services.GetRequiredService<IHumanTokenStore>(), static _ => ValueTask.FromResult<RepoName?>(null)));
        var exit = await new RemoteVerbs(client, new Output(stdout, error, SliceHarness.Json)).Run(["remote", verb, "--json"], ct);
        return (exit, stdout.ToString(), error.ToString());
    }
}
