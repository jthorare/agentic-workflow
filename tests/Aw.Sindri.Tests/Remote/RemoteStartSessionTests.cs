using System.Net;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Starting an agent through the real host's remote port (issue 7039): a paired device with a live credential may, and nobody else there may.
/// tmux, git, the sign-in check and the profile are fakes: nothing here starts an agent.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteStartSessionTests : IAsyncLifetime
{
    private const string Route = "/sindri/sessions";
    private const string Body = """{"repo":"demo","agent":"claude-code","prompt":"hi","worktree":false,"actId":"k3j9x0a1"}""";

    private readonly FakeSessionHost _tmux = new() { AnswersPresence = true };
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeStartChecks _checks = new();
    private readonly InMemorySetupFacts _facts = new();
    private readonly RemoteHost _host;

    public RemoteStartSessionTests()
    {
        var profile = SliceHarness.Profile();
        _profiles.Live = profile with { Profile = profile.Profile with { Repos = [new RepoEntry("demo", StartRig.RepoPath)] } };
        _checks.Folders.Add(StartRig.RepoPath);
        _facts.RepoAnswer = new RepoFact(1) { Items = new SetupItems([new SetupItem("demo", SetupState.Done, "On main at 1a2b3c4")]) };
        _host = new RemoteHost
        {
            More = services => _ = services.AddSingleton<ISessionHost>(_tmux).AddSingleton<ISessionPanes>(_tmux)
                .AddSingleton<IApprovedProfile>(_profiles).AddSingleton<IStartChecks>(_checks)
                .AddSingleton<IOneOffWorktrees>(new FakeOneOffWorktrees()).AddSingleton<ISetupFacts>(_facts),
        };
    }

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_paired_device_starts_an_agent_learns_no_tmux_socket_and_is_named_in_the_ledger()
    {
        var (id, credential) = await _host.Device();

        var started = await _host.Remote.Ask(CallerRequests.Post(Route, Body, RemoteHost.Bearer(credential)));

        Assert.True(started.Status == HttpStatusCode.OK, started.Body);
        using var answer = JsonDocument.Parse(started.Body);
        Assert.Equal(["actId", "id", "state"], answer.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var read = AwJson.Deserialize<StartedSession>(System.Text.Encoding.UTF8.GetBytes(started.Body), SindriJson.CreateOptions());
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        Assert.Null(read.Value.Host);
        _ = Assert.Single(_tmux.Started);
        var events = (await _host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 500, Token)).Value;
        Assert.Equal("remote:" + id.Value, Assert.Single(events, static e => string.Equals(e.Envelope.Type, EventTypes.AgentOp, StringComparison.Ordinal)).Envelope.Actor);
    }

    [Fact]
    public async Task A_paired_device_reads_the_repos_and_agents_by_name_and_the_setup_stays_closed()
    {
        var (_, credential) = await _host.Device();

        var choices = await _host.Remote.Ask(CallerRequests.Get(Route + "/last-start", RemoteHost.Bearer(credential)));
        var setup = await _host.Remote.Ask(CallerRequests.Get("/sindri/setup", RemoteHost.Bearer(credential)));

        Assert.True(choices.Status == HttpStatusCode.OK, choices.Body);
        using var body = JsonDocument.Parse(choices.Body);
        var repo = Assert.Single(body.RootElement.GetProperty("repos").EnumerateArray());
        Assert.Equal(["name", "onboarded"], repo.EnumerateObject().Select(static p => p.Name), StringComparer.Ordinal);
        Assert.Equal(["id", "installed", "label", "signInCommand", "signedIn"], body.RootElement.GetProperty("agents")[0].EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.DoesNotContain(StartRig.RepoPath, choices.Body, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (setup.Status, setup.Code));
    }

    // why: the remote port drops the caller headers of Sindri's own port, so a session that says what it is there is nobody without a device's credential
    [Fact]
    public async Task Nobody_without_a_live_device_credential_starts_an_agent_there()
    {
        var (id, credential) = await _host.Device();
        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);
        (string, string)[][] callers =
        [
            [],
            RemoteHost.Bearer("not-a-credential"),
            RemoteHost.Bearer(credential),
            CallerRequests.Human(_host.Token.Value),
            [("X-Sindri-Caller", "session")],
            [("X-Sindri-Caller", "session"), ("X-Sindri-Client", "mcp"), ("X-Sindri-Token", _host.Token.Value)],
        ];

        foreach (var headers in callers)
        {
            var refused = await _host.Remote.Ask(CallerRequests.Post(Route, Body, headers));

            Assert.Equal(HttpStatusCode.Unauthorized, refused.Status);
        }

        Assert.Empty(_tmux.Started);
    }
}
