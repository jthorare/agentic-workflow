using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>GET /sessions Needs you reasons from open Home lane rows (#3082): limited (rank 1) beats recycle (rank 2), asking stays rank 0 on State, and unmatched or closed rows stay null.</summary>
[Lane(TestLane.Unit)]
public sealed class ListSessionsNeedsYouTests
{
    private readonly SessionsRig _r = new();

    private ListSessionsService Service() => new(_r.Snapshot, _r.Catalog, _r.Base.Profiles, _r.Base.Callers, _r.Base.Clock, new ListSessionsFacts(new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber()), _r.Home), new ListSessionsBoardScope(new ViewsHarness().Views));

    private async Task<SessionList> List() => (await Service().Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;

    private void PutFromTeam(IReadOnlyList<MetaLane> lanes, IReadOnlyList<MetaUsage> usage)
    {
        var team = new MetaTeamRead(RecycleAt: 200_000, lanes, [], usage, RepoDirectory: null, Unavailable: null);
        foreach (var raised in HomeLaneRows.From(team, repo: null, SessionData.T0, new PassThroughScrubber()))
        {
            _r.Home.Put(raised.Row);
        }
    }

    [Fact]
    public async Task ListSessions_attaches_recycle_reason_from_open_home_lane_row()
    {
        PutFromTeam([new MetaLane("ideas", "sindri-ideas", Session: null, Tokens: 210_000, Threshold: 200_000, Verdict: "Recycle")], []);
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        var claude = list.Sessions[0];
        Assert.Equal(new SessionNeedsYou("recycle", Rank: 2, "at 210k, recycle from a digest"), claude.NeedsYou);
        Assert.Null(list.Sessions[1].NeedsYou);
        Assert.Null(list.Sessions[2].NeedsYou);
    }

    [Fact]
    public async Task ListSessions_ranks_limited_above_recycle_when_a_lane_has_both()
    {
        var reset = new DateTimeOffset(2026, 12, 23, 17, 0, 0, TimeSpan.Zero);
        PutFromTeam(
            [new MetaLane("ideas", "sindri-ideas", Session: null, Tokens: 210_000, Threshold: 200_000, Verdict: "Recycle")],
            [new MetaUsage("ideas", State: "Limited", Kind: "Weekly", reset, Agent: "claude-code")]);
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        var claude = list.Sessions[0];
        Assert.NotNull(claude.NeedsYou);
        Assert.Equal(("limited", 1), (claude.NeedsYou.Kind, claude.NeedsYou.Rank));
        Assert.Equal("stopped at its weekly limit, resets Dec 23 17:00 UTC", claude.NeedsYou.Reason);
    }

    [Fact]
    public async Task ListSessions_leaves_NeedsYou_null_for_asking_sessions_and_done_home_rows()
    {
        var askingWithLane = SessionsRig.Codex() with { Team = "sindri", Lane = "web-lane" };
        var team = new MetaTeamRead(
            RecycleAt: 200_000,
            [new MetaLane("ideas", "sindri-ideas", Session: null, Tokens: 210_000, Threshold: 200_000, Verdict: "Recycle"), new MetaLane("web-lane", "sindri-web-lane", Session: null, Tokens: 220_000, Threshold: 200_000, Verdict: "Recycle")],
            [],
            [],
            RepoDirectory: null,
            Unavailable: null);
        foreach (var raised in HomeLaneRows.From(team, repo: null, SessionData.T0, new PassThroughScrubber()))
        {
            var row = raised.Row.Id.Value.EndsWith(":ideas", StringComparison.Ordinal) ? raised.Row with { State = HomeState.Done } : raised.Row;
            _r.Home.Put(row);
        }

        _ = _r.Publish([SessionsRig.Claude(), askingWithLane]);
        using var human = _r.Human();

        var list = await List();

        Assert.All(list.Sessions, s => Assert.Null(s.NeedsYou));
    }

    [Fact]
    public async Task ListSessions_matches_recycle_row_by_session_link_when_lane_is_absent()
    {
        var claudeNoLane = SessionsRig.Claude() with { Team = null, Lane = null };
        PutFromTeam([new MetaLane("alpha", "sindri-alpha", Session: SessionsRig.ClaudeId, Tokens: 205_000, Threshold: 200_000, Verdict: "Recycle")], []);
        _ = _r.Publish([claudeNoLane]);
        using var human = _r.Human();

        var list = await List();

        Assert.Equal(new SessionNeedsYou("recycle", Rank: 2, "at 205k, recycle from a digest"), list.Sessions[0].NeedsYou);
    }

    [Fact]
    public async Task ListSessions_does_not_give_a_lane_row_that_names_another_session_to_the_lanes_new_session()
    {
        PutFromTeam([new MetaLane("ideas", "sindri-ideas", Session: SessionsRig.CodexId, Tokens: 210_000, Threshold: 200_000, Verdict: "Recycle")], []);
        _ = _r.Publish([SessionsRig.Claude()]);
        using var human = _r.Human();

        var list = await List();

        Assert.Null(list.Sessions[0].NeedsYou);
    }
}
