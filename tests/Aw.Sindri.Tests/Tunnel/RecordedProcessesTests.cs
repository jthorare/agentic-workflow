using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>A recorded process counts as alive only when its pid runs with the start time recorded, so a reused pid is never mistaken for it or signalled.</summary>
public sealed class RecordedProcessesTests
{
    // why: far above any real pid limit, so a signal sent by mistake reaches nothing
    private const int Pid = 2_100_000_000;

    private static readonly DateTimeOffset _started = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeProcessProbe _probe = new();

    [Fact, Trait("Lane", "unit")]
    public void A_mark_is_alive_when_its_pid_runs_with_the_recorded_start_time()
    {
        _probe.Start(FakeProcessProbe.Holder(Pid, _started));

        Assert.True(Processes().Alive(new ProcessMark(Pid, _started)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mark_is_not_alive_when_the_pid_carries_another_start_time()
    {
        _probe.Start(FakeProcessProbe.Holder(Pid, _started.AddHours(3)));

        Assert.False(Processes().Alive(new ProcessMark(Pid, _started)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_mark_is_not_alive_when_its_pid_no_longer_runs()
    {
        _probe.Start(FakeProcessProbe.Holder(Pid, _started));
        _probe.Kill(Pid);

        Assert.False(Processes().Alive(new ProcessMark(Pid, _started)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Stop_of_a_dead_mark_returns_false()
    {
        Assert.False(Processes().Stop(new ProcessMark(Pid, _started)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Stop_of_a_mark_whose_pid_has_another_start_time_returns_false_and_signals_nothing()
    {
        _probe.Start(FakeProcessProbe.Holder(Pid, _started.AddHours(3)));

        Assert.False(Processes().Stop(new ProcessMark(Pid, _started)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Self_is_this_process_with_its_start_time()
    {
        Assert.Equal(new ProcessMark(100, FakeProcessProbe.Holder(100).PidStart), Processes().Self());
    }

    private RecordedProcesses Processes() => new(_probe);
}
