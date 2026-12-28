using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.SessionExit;
using Aw.Sindri.Features.SessionHeartbeat;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.SessionExit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.ApiGoldens.WrapSessionScenarios;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.SessionReports;

[Lane(TestLane.Integration)]
public sealed class LostSessionRegressionHeartbeatTests
{
    [Theory(Timeout = 60_000)]
    [InlineData(29, 88, 126)]
    [InlineData(28, 81, 128)]
    public async Task Staggered_beats_are_proven_and_audited_during_both_provisioning_windows(int begin, int duration, int sweep)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml);
        var first = await StartLaunch(host, ct);
        var second = await StartLaunch(host, LaunchId.From("LCH-00000000000000000000000000000002"), ct);
        var silent = await StartLaunch(host, LaunchId.From("LCH-00000000000000000000000000000003"), ct);
        var gate = host.App.Services.GetRequiredService<CommandGateLock>();
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        var live = host.App.Services.GetRequiredService<LaunchLiveness>();
        var start = host.Now();
        live.Beat(first, start);
        live.Beat(second, start);
        live.Beat(silent, start);
        clock.Advance(TimeSpan.FromSeconds(begin));
        Assert.True(await gate.Enter(clock, ct));
        try
        {
            await Refused(host, silent, start);
            await BeatStaggered(host, first, second, start);
            clock.Advance(start.AddSeconds(begin + duration) - host.Now());
        }
        finally
        {
            gate.Exit();
        }

        clock.Advance(start.AddSeconds(sweep) - host.Now());
        Assert.Equal(silent, Assert.Single(live.Silent(host.Now(), LaunchRules.LostAfter)));
        await using var scope = host.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<LaunchSessionEvents>();
        Assert.False(await events.EndIfSilent(first, ct));
        Assert.False(await events.EndIfSilent(second, ct));
        Assert.True(await events.EndIfSilent(silent, ct));
        await CheckAudit(host, silent, ct);
    }

    private static async Task Refused(GoldenHost host, LaunchId launch, DateTimeOffset start)
    {
        var wrong = await host.Http.Ask(Post(Route(launch, "heartbeat"), "{}", Wrap("wrong")));
        Assert.Equal(HttpStatusCode.Forbidden, wrong.Status);
        Assert.Contains("SND-AUTH-003", wrong.Body, StringComparison.Ordinal);
        Assert.Equal(start, host.App.Services.GetRequiredService<LaunchLiveness>().LastBeat(launch));
    }

    // Each live wrapper beats at 30, 60 and 90 s, the second one second after the first.
    private static async Task BeatStaggered(GoldenHost host, LaunchId first, LaunchId second, DateTimeOffset start)
    {
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        for (var at = 30; at <= 90; at += 30)
        {
            clock.Advance(start.AddSeconds(at) - host.Now());
            await Beat(host, first);
            clock.Advance(TimeSpan.FromSeconds(1));
            await Beat(host, second);
        }
    }

    private static async Task CheckAudit(GoldenHost host, LaunchId silent, CancellationToken ct)
    {
        var rows = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value;
        var factory = host.App.Services.GetRequiredService<EventFactory>();
        var audits = rows.Where(static row => string.Equals(row.Envelope.Type, EventTypes.CommandHandled, StringComparison.Ordinal))
            .Select(row => factory.Payload<CommandHandled>(row).Value)
            .Where(static row => string.Equals(row.Command.Value, "SessionHeartbeat", StringComparison.Ordinal)).ToArray();
        Assert.Equal("SND-AUTH-003", Assert.Single(audits, static row => row.Outcome == CommandOutcome.Refused).Code);
        Assert.Equal(6, audits.Count(static row => row.Outcome == CommandOutcome.Accepted));
        var ended = factory.Payload<SessionEnded>(Assert.Single(rows, static row => string.Equals(row.Envelope.Type, EventTypes.SessionEnded, StringComparison.Ordinal))).Value;
        Assert.Equal((silent, SessionEndReason.Lost), (ended.Launch, ended.Reason));
    }

    [Fact]
    public async Task A_heartbeat_queued_behind_exit_cannot_reopen_the_session()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new SessionHarness();
        await harness.Started();
        var exit = new SessionExitService(harness.Events(), new RecordingUsageSampler(harness), new NoTerminal(), new FakeGraphLaunchRuns(), TimeProvider.System);
        var beat = new SessionHeartbeatService(harness.Events(), harness.Revival());
        var turn = await harness.Liveness.Sessions.Turn(A.FirstLaunchId, ct);
        var ending = exit.Handle(A.SessionExitRequest().Build(), ct).AsTask();
        var reporting = beat.Handle(A.SessionHeartbeatRequest().WithSessionId(ReportedId).Build(), ct).AsTask();
        turn.Dispose();
        Assert.True((await ending).IsSuccess);
        Assert.Equal("SND-AUTH-003", (await reporting).Error.Code);
        Assert.Null(harness.Liveness.LastBeat(A.FirstLaunchId));
        Assert.Equal(EventTypes.SessionEnded, Assert.Single(harness.Views.Slice.Store.Events).Envelope.Type);
    }

    [Fact]
    public async Task A_restart_forgets_timing_but_accepts_the_live_wrappers_next_proven_beat()
    {
        var ct = TestContext.Current.CancellationToken;
        using var home = new TempHome();
        LaunchId launch;
        await using (var first = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, home: home.Path))
        {
            launch = await StartLaunch(first, ct);
            await Beat(first, launch);
            await JobHost.ReleaseLease(first, ct);
        }

        await using var restarted = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, home: home.Path, idScope: 1);
        await ViewScenarios.CatchUp(restarted, ct);
        var live = restarted.App.Services.GetRequiredService<LaunchLiveness>();
        Assert.Null(live.LastBeat(launch));
        await Beat(restarted, launch);
    }

    private static async Task Beat(GoldenHost host, LaunchId launch)
    {
        var answer = await host.Http.Ask(Post(Route(launch, "heartbeat"), "{}", Wrap(Proof)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal(host.Now(), host.App.Services.GetRequiredService<LaunchLiveness>().LastBeat(launch));
    }
}
