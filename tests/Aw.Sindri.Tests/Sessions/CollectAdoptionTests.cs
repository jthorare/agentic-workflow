using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A process first seen bare, then adopted through its fleet state file (#3709): one session, no 'ended' row for the pid key.</summary>
public sealed class CollectAdoptionTests
{
    private const string Id = "aaaaaaaa-0000-4000-8000-000000000010";

    private readonly CollectorHarness _c = new();

    [Fact, Trait("Lane", "unit")]
    public async Task A_process_adopted_by_its_fleet_file_is_one_live_row_and_no_ended_row()
    {
        _ = _c.Fake.With(Proc(10, 1, "claude", argv0: "claude", ticks: 100), cwd: "/w/api");
        _ = await _c.Pass();
        Assert.Equal("claude-code/pid-10-100", Assert.Single(_c.Snapshot.Current!.Sessions).Ref.ToString());

        _ = _c.Fleet.With(Hook(HookState.Running, _c.Now) with { Session = SessionId.From(Id), AgentPid = 10, AgentStartTicks = 100 });
        _ = await _c.After(TimeSpan.FromSeconds(2));

        Assert.Equal($"claude-code/{Id}", Assert.Single(_c.Snapshot.Current!.Sessions).Ref.ToString());
        Assert.Empty(_c.Snapshot.Current.RecentlyEnded);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pid_that_left_for_good_is_still_recently_ended()
    {
        _ = _c.Fake.With(Proc(10, 1, "claude", argv0: "claude", ticks: 100), cwd: "/w/api");
        _ = await _c.Pass();

        _c.Fake.Exit(10);
        _ = await _c.After(TimeSpan.FromSeconds(2));

        Assert.Equal("claude-code/pid-10-100", Assert.Single(_c.Snapshot.Current!.RecentlyEnded).Session.Ref.ToString());
    }
}
