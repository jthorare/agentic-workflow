using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>A one-off session Sindri started, with no launch, that stopped on a usage limit says so on its row (issue 5953).</summary>
public sealed class ListSessionsOneOffLimitTests
{
    private const string Name = "sindri-abcdefgh12345678";

    private static readonly DateTimeOffset _limitedAt = SessionData.T0.AddSeconds(30);

    private readonly SessionsRig _r = new();

    private async Task<SessionRow> Row(ObservedSession session, IClaudeLimits? claude = null, ICodexLimits? codex = null)
    {
        _ = _r.Publish([session]);
        using var human = _r.Human();
        var facts = new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber(), _r.Files, codex, claude);
        var service = new ListSessionsService(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, _r.Base.Clock, facts, new ListSessionsBoardScope(new ViewsHarness().Views));
        return Assert.Single((await service.Handle(new ListSessionsRequest(), SessionsRig.Token)).Value.Sessions);
    }

    private static ObservedSession Started(string provider, string id, string socket = "sindri", string name = Name) =>
        SessionData.Session(provider, id, SessionState.Running, since: SessionData.T0, pid: 444) with
        {
            IdKnown = true,
            Cwd = "/work/tree",
            StartedAt = SessionData.T0,
            Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1000/aw-sindri", socket, name, "%1") },
        };

    [Fact, Trait("Lane", "unit")]
    public async Task A_one_off_Claude_session_whose_transcript_ends_on_a_limit_says_since_when()
    {
        var row = await Row(Started("claude-code", SessionsRig.ClaudeId), new Claude(SessionsRig.ClaudeId, _limitedAt));

        Assert.Equal((_limitedAt, false), (row.LimitedSince, row.LimitOnOwnAccount));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("default", Name)]
    [InlineData("sindri", "main")]
    public async Task A_session_Sindri_did_not_start_is_not_read(string socket, string name)
    {
        var row = await Row(Started("claude-code", SessionsRig.ClaudeId, socket, name), new Claude(SessionsRig.ClaudeId, _limitedAt));

        Assert.Null(row.LimitedSince);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_limit_from_before_the_session_started_is_not_this_ones()
    {
        var row = await Row(Started("claude-code", SessionsRig.ClaudeId), new Claude(SessionsRig.ClaudeId, SessionData.T0.AddHours(-1)));

        Assert.Null(row.LimitedSince);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(SessionsRig.CodexId, true)]
    [InlineData("another", false)]
    public async Task A_one_off_Codex_session_reads_its_own_records(string recorded, bool limited)
    {
        var row = await Row(Started("codex", SessionsRig.CodexId), codex: new Codex(new CodexTurn(recorded, "/work/tree", _limitedAt, OwnAccount: true)));

        Assert.Equal((limited ? (DateTimeOffset?)_limitedAt : null, limited), (row.LimitedSince, row.LimitOnOwnAccount));
    }

    private sealed class Claude(string session, DateTimeOffset at) : IClaudeLimits
    {
        public DateTimeOffset? LimitedAt(SessionId asked) => string.Equals(asked.Value, session, StringComparison.Ordinal) ? at : null;
    }

    private sealed class Codex(params CodexTurn[] turns) : ICodexLimits
    {
        public bool Stopped(string worktree, DateTimeOffset since) => Turns(new HashSet<string>(StringComparer.Ordinal) { worktree }, since) is [{ LimitedAt: not null }, ..];

        public IReadOnlyList<CodexTurn> Turns(IReadOnlySet<string> worktrees, DateTimeOffset since) => [.. turns.Where(t => worktrees.Contains(t.Worktree))];
    }
}
