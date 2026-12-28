using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>A session Sindri launched that stopped on a usage limit says so on its row (issue 5953).</summary>
public sealed class ListSessionsLimitTests
{
    private static readonly DateTimeOffset _limitedAt = SessionData.T0.AddSeconds(30);

    private readonly SessionsRig _r = new();
    private readonly LaunchId _launch = LaunchId.From(SessionsRig.Launch);

    private async Task<SessionList> List(ICodexLimits? codex = null)
    {
        var facts = new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber(), _r.Files, codex);
        var service = new ListSessionsService(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, _r.Base.Clock, facts, new ListSessionsBoardScope(new ViewsHarness().Views));
        return (await service.Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launched_session_whose_hook_marked_a_limit_says_since_when()
    {
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var before = await List();
        _r.Files.HitLimit(_launch);
        var after = await List();

        Assert.All(before.Sessions, static s => Assert.Null(s.LimitedSince));
        Assert.All(after.Sessions, static s => Assert.False(s.LimitOnOwnAccount));
        Assert.Equal([null, null, DateTimeOffset.UnixEpoch], after.Sessions.Select(static s => s.LimitedSince));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("codex", true, true)]
    [InlineData("codex", false, false)]
    [InlineData("claude-code", true, false)]
    public async Task A_launched_Codex_session_stopped_on_its_limit_says_when_the_limit_was(string agent, bool stopped, bool limited)
    {
        Note(agent);
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var row = (await List(new Limits(Turn("any", stopped, own: true)))).Sessions[2];

        Assert.Equal(limited ? (DateTimeOffset?)_limitedAt : null, row.LimitedSince);
        Assert.Equal(limited, row.LimitOnOwnAccount);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_of_another_account_is_not_said_to_be_on_the_owners()
    {
        Note("codex");
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var row = (await List(new Limits(Turn("any", stopped: true, own: false)))).Sessions[2];

        Assert.Equal((_limitedAt, false), (row.LimitedSince, row.LimitOnOwnAccount));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_session_whose_id_is_known_reads_only_its_own_records(bool ownStopped, bool limited)
    {
        Note("codex");
        _ = _r.Publish([SessionsRig.Codex() with { LaunchId = _launch, State = SessionState.Idle }]);
        using var human = _r.Human();

        var codex = new Limits(Turn("another", stopped: true, own: true), Turn(SessionsRig.CodexId, ownStopped, own: true));
        var row = Assert.Single((await List(codex)).Sessions);

        Assert.Equal(limited, row.LimitedSince is not null);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_records_are_scanned_once_for_a_list()
    {
        var second = LaunchId.From("LCH-" + new string('b', 32));
        Note("codex");
        _r.Files.Notes[second] = new LaunchSessionNote("codex", "/work/tree", SessionData.T0);
        _ = _r.Publish([SessionsRig.Cursor(), SessionsRig.Codex() with { LaunchId = second, State = SessionState.Idle }]);
        using var human = _r.Human();
        var codex = new Limits(Turn("any", stopped: true, own: true));

        _ = await List(codex);

        Assert.Equal(1, codex.Scans);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_is_at_work_is_not_listed_as_stopped()
    {
        Note("codex");
        _r.Files.HitLimit(_launch);
        _ = _r.Publish([SessionsRig.Cursor() with { State = SessionState.Running }]);
        using var human = _r.Human();

        var row = Assert.Single((await List(new Limits(Turn("any", stopped: true, own: true)))).Sessions);

        Assert.Null(row.LimitedSince);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_Claude_session_stays_listed_until_it_works_again()
    {
        _r.Files.HitLimit(_launch);
        _r.Files.EndTurn(_launch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        Assert.Equal(DateTimeOffset.UnixEpoch, list.Sessions[2].LimitedSince);
    }

    private void Note(string agent) => _r.Files.Notes[_launch] = new LaunchSessionNote(agent, "/work/tree", SessionData.T0);

    private static CodexTurn Turn(string session, bool stopped, bool own) => new(session, "/work/tree", stopped ? _limitedAt : null, own);

    private sealed class Limits(params CodexTurn[] turns) : ICodexLimits
    {
        public int Scans { get; private set; }

        public bool Stopped(string worktree, DateTimeOffset since) => Turns(new HashSet<string>(StringComparer.Ordinal) { worktree }, since) is [{ LimitedAt: not null }, ..];

        public IReadOnlyList<CodexTurn> Turns(IReadOnlySet<string> worktrees, DateTimeOffset since)
        {
            Scans++;
            return [.. turns.Where(t => worktrees.Contains(t.Worktree))];
        }
    }
}
