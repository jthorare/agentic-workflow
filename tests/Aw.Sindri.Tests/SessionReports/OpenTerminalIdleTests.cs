using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>A terminal of the app or the phone that is open on an agent keeps it from the idle sweep for a while (issue 6752).</summary>
[Lane(TestLane.Unit)]
public sealed class OpenTerminalIdleTests
{
    private static readonly SessionRef _session = new(AgentId.From("claude-code"), SessionId.From("11111111-1111-1111-1111-111111111111"));
    private readonly SessionHarness _s = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(29, null, true)]
    [InlineData(31, null, false)]
    [InlineData(45, 20, true)]
    [InlineData(51, 20, false)]
    public async Task An_open_terminal_keeps_the_agent_for_thirty_minutes_after_its_turn_or_the_last_key(int after, int? keyAt, bool held)
    {
        var terminals = new TerminalInputTimes(_s.Views.Slice.Clock);
        var takeovers = Takeovers(terminals);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        using var open = terminals.Watch(_session);
        if (keyAt is { } minute)
        {
            _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(minute));
            terminals.Typed(_session);
            after -= minute;
        }

        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(after));

        Assert.Equal(held, await takeovers.Held(A.FirstLaunchId, Token));
    }

    [Fact]
    public async Task A_closed_terminal_keeps_nothing()
    {
        var terminals = new TerminalInputTimes(_s.Views.Slice.Clock);
        var takeovers = Takeovers(terminals);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        terminals.Watch(_session).Dispose();

        Assert.False(await takeovers.Held(A.FirstLaunchId, Token));
    }

    [Fact]
    public async Task A_terminal_opened_by_the_launchs_name_holds_too()
    {
        var terminals = new TerminalInputTimes(_s.Views.Slice.Clock);
        var takeovers = Takeovers(terminals);
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);
        using var open = terminals.Watch(new SessionRef(_session.Provider, SessionId.From(LaunchSessionName.For(A.FirstLaunchId))));

        Assert.True(await takeovers.Held(A.FirstLaunchId, Token));
    }

    // why: the times are only in memory, so after a restart a person may have typed right before it
    [Fact]
    public void After_a_start_of_serve_its_start_time_counts_as_the_last_key()
    {
        var started = _s.Views.Slice.Clock.GetUtcNow();
        var terminals = new TerminalInputTimes(_s.Views.Slice.Clock);
        using var open = terminals.Watch(_session);
        var turn = started - TimeSpan.FromHours(5);
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(29));
        var early = terminals.Keeps(_session, A.FirstLaunchId, turn, TimeSpan.FromMinutes(30));
        _s.Views.Slice.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal((started, true, false), (terminals.At(_session, A.FirstLaunchId), early, terminals.Keeps(_session, A.FirstLaunchId, turn, TimeSpan.FromMinutes(30))));
    }

    private StepTakeovers Takeovers(TerminalInputTimes terminals) => new(new Resumed(), new NoInstances(), _s.Files, new FakeSessionHost(), terminals: terminals);

    // a resumed session of the conversation: nobody's, so only an open terminal holds it
    private sealed class Resumed : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LaunchRow?>(new LaunchRow(
            launch, A.FirstItemId, Repo: null, LaunchMode.Resume, _session.Provider, "click", LaunchState.Started,
            KnownInstants.Epoch, OutcomeAt: KnownInstants.Epoch, Code: null, Message: null, Stage: null, _session.Id, ReportedSessionId: null,
            TabTitle: null, Viewer: null, Late: false, Attach: ["tmux", "attach"], CatalogSource: null, ArgvHash: null, Ended: null,
            new LaunchStep(), Sequence: 1)
        { Resumes = LaunchId.From("LCH-" + new string('c', 32)) }));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoInstances : IInstanceReader
    {
        public ValueTask<Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) => throw new InvalidOperationException("no step here");
    }
}
