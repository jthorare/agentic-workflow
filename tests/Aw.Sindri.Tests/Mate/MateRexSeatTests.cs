using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// A Mate hosted in Rex before Rex places its block (issue 5966, review B2): Rex has the session, no block is found yet and tmux has none.
/// That Mate runs. A start must not record it as gone, and a host that does not answer is no sign that it ended.
/// </summary>
public sealed class MateRexSeatTests
{
    private readonly FakeSessionHost _host = new() { AnswersPresence = true };
    private readonly InMemoryMateRecordStore _records = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetMateService Read(IMateRexHost rex) =>
        new(new MateSeat(_host, _host, rex), new FakeMateForwarder(port: 4242), new FixedCallerContextAccessor(A.Caller().Session().Build()), _records);

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_whose_rex_block_is_not_placed_yet_reads_running_with_nothing_to_attach_to()
    {
        _records.Record = new MateRecord(Wanted: true) { ForwarderPort = 4242, Launch = A.FirstLaunchId };
        var status = await Read(new QuietRex(presence: true)).Handle(new GetMateRequest(), Token);

        Assert.Equal("running", status.Value.State);
        Assert.Null(status.Value.Attach);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_session_anywhere_the_mate_reads_stopped()
    {
        var status = await Read(new QuietRex(presence: false)).Handle(new GetMateRequest(), Token);

        Assert.Equal("stopped", status.Value.State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_in_rex_is_recorded_as_wanted_before_rex_places_the_block()
    {
        var seat = new MateSeat(_host, _host, new QuietRex(presence: true));

        var started = await MateServices.Restart(seat, new FakeMateForwarder(port: 4242), new StartsInRex(), _records).Handle(new RestartMateRequest(Fresh: true), Token);

        Assert.Equal("running", started.Value.State);
        Assert.True(_records.Record?.Wanted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_whose_agent_is_not_seen_afterwards_stays_wanted_and_only_a_look_ends_the_record()
    {
        var seat = new MateSeat(_host, _host, new QuietRex(presence: false));

        var started = await MateServices.Restart(seat, new FakeMateForwarder(port: 4242), new StartsInRex(), _records).Handle(new RestartMateRequest(Fresh: true), Token);

        Assert.Equal("stopped", started.Value.State);
        Assert.True(_records.Record?.Wanted);
    }

    // A start that Rex took: no tmux session is made.
    private sealed class StartsInRex : IMateStarter
    {
        public ValueTask<Result<MateRecord>> Start(int forwarderPort, MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<MateRecord>>(new MateRecord(Wanted: true, AgentId.From("claude-code")));
    }
}
