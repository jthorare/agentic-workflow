using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>Since when a session runs (issue 6840): the hook writes a new time at every tool call, and the count goes on from the first.</summary>
public sealed class CollectRunningSinceTests
{
    private readonly CollectorHarness _c = new();

    private async Task<ObservedSession> PassWith(HookState state, DateTimeOffset at, long ticks = 100)
    {
        _ = _c.Fake.With(Proc(10, 1, "claude", argv0: "claude", ticks: ticks), cwd: "/w/api");
        _ = _c.Records.With(new ClaudeRecord(10, ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)) { Session = SessionId.From("s1"), Kind = "interactive", Cwd = "/w/api" });
        _ = _c.Fleet.With(Hook(state, at));
        _ = await _c.Pass();
        return Assert.Single(_c.Snapshot.Current!.Sessions);
    }

    private DateTimeOffset Later()
    {
        _c.Base.Clock.Advance(TimeSpan.FromMinutes(5));
        return _c.Now;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pass_keeps_the_time_a_session_began_to_run_across_tool_calls()
    {
        var began = _c.Now;
        _ = await PassWith(HookState.Running, began);
        _ = await PassWith(HookState.Running, Later());

        var seen = await PassWith(HookState.Running, Later());

        Assert.Equal((SessionState.Running, StateSource.Hook, began), (seen.State, seen.Source, seen.Since));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HookState.Idle)]
    [InlineData(HookState.Asking)]
    public async Task Pass_counts_from_the_new_start_after_a_session_stopped_running(HookState between)
    {
        _ = await PassWith(HookState.Running, _c.Now);
        _ = await PassWith(between, Later());
        var again = Later();

        var seen = await PassWith(HookState.Running, again);

        Assert.Equal((SessionState.Running, again), (seen.State, seen.Since));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pass_takes_the_later_time_of_a_session_that_stays_idle()
    {
        _ = await PassWith(HookState.Idle, _c.Now);
        var last = Later();

        var seen = await PassWith(HookState.Idle, last);

        Assert.Equal((SessionState.Idle, last), (seen.State, seen.Since));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pass_takes_the_first_known_time_when_the_one_before_was_unknown()
    {
        _ = await PassWith(HookState.Running, DateTimeOffset.MinValue);
        var known = Later();

        var seen = await PassWith(HookState.Running, known);

        Assert.Equal(known, seen.Since);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pass_counts_anew_when_another_process_runs_the_same_session()
    {
        _ = await PassWith(HookState.Running, _c.Now);
        var resumed = Later();

        var seen = await PassWith(HookState.Running, resumed, ticks: 200);

        Assert.Equal(resumed, seen.Since);
    }
}
