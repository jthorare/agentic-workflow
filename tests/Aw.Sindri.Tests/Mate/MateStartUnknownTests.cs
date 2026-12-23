using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A start that may not replace a Mate (issue 5668) starts and ends nothing when Rex or tmux can't say whether one runs.</summary>
public sealed class MateStartUnknownTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aw-mate-rex-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_start_does_nothing_when_it_cannot_tell_whether_the_mate_runs(bool rexIsSilent)
    {
        var ct = TestContext.Current.CancellationToken;
        // a Mate runs: in Rex when Rex is the silent one, else in tmux. Neither answers in time
        var sessions = new FakeSessionHost { AnswersPresence = true };
        await sessions.Start(new HostSession(MateSession.Name, _folder, ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), ct);
        sessions.ExistsAnswersFalse = !rexIsSilent;
        if (rexIsSilent)
        {
            _ = await sessions.Stop(new HostRef(HostKind.Tmux, MateSession.Name), ct);
        }

        var rex = new QuietRex(rexIsSilent ? null : false);
        var starter = new CountingStarter();
        var run = new RestartMateRun(new MateSessionTests.NeverStops(), TimeProvider.System, NullLogger<RestartMateRun>.Instance);
        var service = new RestartMateService(sessions, sessions, new FakeMateForwarder(port: 4242), starter, new FixedCallerContextAccessor(A.Caller().Human().Build()), run, rex);

        var answer = await service.Handle(new RestartMateRequest(OnlyIfStopped: true), ct);

        Assert.True(answer.IsError);
        Assert.Equal(SindriErrors.MateStandingUnknown.Code, answer.Error.Code);
        Assert.Equal((0, 0), (starter.Starts, rex.Stops));
        sessions.ExistsAnswersFalse = false;
        Assert.Equal(!rexIsSilent, await sessions.Exists(new HostRef(HostKind.Tmux, MateSession.Name), ct));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"sessions":[{"label":"sindri-mate","session_id":"session:01a2951f-49fe-7887-b000-c1ea7b801a23"}]}""", true)]
    [InlineData("""{"sessions":[]}""", false)]
    [InlineData(null, null)]
    public async Task Rex_says_whether_a_mate_session_exists_or_nothing_when_it_does_not_answer_in_time(string? listing, bool? expected)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "rex"), string.Empty, TestContext.Current.CancellationToken);
        var runner = new FakeToolRunner(listing is null ? ToolRun.TimedOut : new ToolRun(ToolOutcome.Exited, 0, listing));
        var host = new RexMateHost(runner, name => string.Equals(name, "PATH", StringComparison.Ordinal) ? _folder : null, systemFolders: []);

        Assert.Equal(expected, await host.Presence(TestContext.Current.CancellationToken));
    }

    private sealed class QuietRex(bool? presence) : IMateRexHost
    {
        public int Stops { get; private set; }

        public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

        public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult(presence);

        public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<MateRexBlock?>>((MateRexBlock?)null);

        public ValueTask Stop(CancellationToken cancellationToken)
        {
            Stops++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CountingStarter : IMateStarter
    {
        public int Starts { get; private set; }

        public ValueTask<Result<HostRef>> Start(int forwarderPort, CancellationToken cancellationToken)
        {
            Starts++;
            return ValueTask.FromResult<Result<HostRef>>(new HostRef(HostKind.Tmux, MateSession.Name));
        }
    }
}
