using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A start of the Mate that is stuck in work no token can end (issue 7149) still answers at its limit, and so does the press after it.</summary>
public sealed class MateStuckStartTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSessionHost _sessions = new() { AnswersPresence = true };
    private readonly OneStart _starter = new();

    [Fact(Timeout = 60_000), Trait("Lane", "unit")]
    public async Task A_stuck_start_ends_with_a_reason_at_its_limit_and_the_next_press_does_too()
    {
        var ct = TestContext.Current.CancellationToken;
        using var forwarder = new StuckForwarder();
        var service = Restart(forwarder);
        try
        {
            var first = Task.Run(() => service.Handle(new RestartMateRequest(), ct).AsTask(), ct);
            await forwarder.Entered.Task.WaitAsync(_patience, RealTime.Clock, ct);
            _time.Advance(RestartMateRun.Limit);
            var stuck = await first.WaitAsync(_patience, RealTime.Clock, ct);

            var second = service.Handle(new RestartMateRequest(), ct).AsTask();
            _time.Advance(RestartMateRun.Limit);
            var behind = await second.WaitAsync(_patience, RealTime.Clock, ct);

            Assert.Equal(["SND-MATE-002", "SND-MATE-002"], [stuck.Error.Code, behind.Error.Code]);
            Assert.Contains("90 s", stuck.Error.Message, StringComparison.Ordinal);
            Assert.Contains("earlier start", behind.Error.Message, StringComparison.Ordinal);
            Assert.Equal(0, _starter.Starts);
        }
        finally
        {
            forwarder.Release.Set();   // the turn is one for the whole process: other tests wait for it
        }

        // the stuck work ended without a Mate, and gave its turn back
        var third = await Restart(new FakeMateForwarder(port: 4242)).Handle(new RestartMateRequest(), ct).AsTask().WaitAsync(_patience, RealTime.Clock, ct);
        Assert.False(third.IsError);
        Assert.Equal(1, _starter.Starts);
    }

    private RestartMateService Restart(IMateForwarder forwarder)
    {
        var seat = new MateSeat(_sessions, _sessions, new QuietRex(presence: false));
        return new(
            new MateRunner(seat, forwarder, _starter, new InMemoryMateRecordStore(), new MateStarts(), MateServices.NoAgents(_time)) { Settle = TimeSpan.Zero },
            seat,
            forwarder,
            new FixedCallerContextAccessor(A.Caller().Human().Build()),
            new RestartMateRun(new MateSessionTests.NeverStops(), _time, NullLogger<RestartMateRun>.Instance));
    }

    /// <summary>Blocks its caller's thread and looks at no token, as the walk over a large folder did.</summary>
    private sealed class StuckForwarder : IMateForwarder, IDisposable
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ManualResetEventSlim Release { get; } = new();

        public LaunchId? Launch => null;

        public int? Port => null;

        public ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken)
        {
            _ = Entered.TrySetResult();
            Release.Wait(CancellationToken.None);
            return ValueTask.FromResult<Result<int>>(4242);
        }

        public void Dispose() => Release.Dispose();
    }

    private sealed class OneStart : IMateStarter
    {
        public int Starts { get; private set; }

        public ValueTask<Result<MateRecord>> Start(int forwarderPort, MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken)
        {
            Starts++;
            return ValueTask.FromResult<Result<MateRecord>>(new MateRecord(Wanted: true));
        }
    }
}
