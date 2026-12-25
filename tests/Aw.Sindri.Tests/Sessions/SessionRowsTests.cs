using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Tests.ListSessions;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The shared lookup (collector spec CA-2, CA-9).</summary>
public sealed class SessionRowsTests
{
    private static readonly SessionSnapshot _pass = new(SessionsRig.Three, [], [], SessionData.T0);

    [Fact, Trait("Lane", "unit")]
    public void Find_answers_the_session_for_its_ref_and_null_for_an_unknown_one()
    {
        Assert.NotNull(SessionRows.Find(_pass, SessionsRig.Claude().Ref));
        Assert.Null(SessionRows.Find(new SessionSnapshot([], [], [], SessionData.T0), SessionsRig.Claude().Ref));
    }

    [Fact, Trait("Lane", "unit")]
    public void Unavailable_reads_the_typed_reason_not_the_sentence()
    {
        var reworded = new SessionProblem("processes", "SND-SESSION-002", "any wording") { Reason = UnavailableReason.ProcUnreadable };
        var sentenceOnly = new SessionProblem("processes", "SND-SESSION-002", "Sindri can't see agent sessions on this system: disabled");

        Assert.Equal("proc-unreadable", SessionRows.Unavailable([reworded])!.Message);
        Assert.Null(SessionRows.Unavailable([sentenceOnly]));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/work/api", null)]
    [InlineData("/work/api/", null)]
    [InlineData("/work/api/.claude/worktrees/ideas", ".claude/worktrees/ideas")]
    [InlineData("/wt/api/oneoff-261224-2121-say-hello", "../../wt/api/oneoff-261224-2121-say-hello")]
    [InlineData("/work/api-oneoff", "../api-oneoff")]
    public void A_row_names_its_worktree_as_the_path_from_the_checkout(string cwd, string? expected)
    {
        var row = SessionRows.Of(SessionsRig.Claude() with { Cwd = cwd }, entry: null, "/work/api");

        Assert.Equal(expected, row.Worktree);
    }
}
