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
        Assert.Equal([null, null, DateTimeOffset.UnixEpoch], after.Sessions.Select(static s => s.LimitedSince));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("codex", true, true)]
    [InlineData("codex", false, false)]
    [InlineData("claude-code", true, false)]
    public async Task A_launched_Codex_session_stopped_on_its_limit_says_it_from_its_records(string agent, bool stopped, bool limited)
    {
        _r.Files.Notes[_launch] = new LaunchSessionNote(agent, "/work/tree", SessionData.T0);
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var row = (await List(new Limits(stopped))).Sessions[2];

        Assert.Equal(limited ? (DateTimeOffset?)row.Since : null, row.LimitedSince);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_Codex_session_that_is_at_work_is_not_read_as_stopped()
    {
        _r.Files.Notes[_launch] = new LaunchSessionNote("codex", "/work/tree", SessionData.T0);
        _ = _r.Publish([SessionsRig.Cursor() with { State = SessionState.Running }]);
        using var human = _r.Human();

        var row = Assert.Single((await List(new Limits(Stops: true))).Sessions);

        Assert.Null(row.LimitedSince);
    }

    private sealed record Limits(bool Stops) : ICodexLimits
    {
        public bool Stopped(string worktree, DateTimeOffset since) => Stops && string.Equals(worktree, "/work/tree", StringComparison.Ordinal) && since == SessionData.T0;
    }
}
