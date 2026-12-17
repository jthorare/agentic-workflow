using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.ListWorktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Which live session a worktree row names (issue 5042): the one whose working folder is the worktree or below it, the last started when there are several.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeSessionsTests
{
    private static ObservedSession Session(string id, string? cwd, int startedMinute = 0) =>
        new(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch)
        {
            Cwd = cwd,
            StartedAt = KnownInstants.Epoch.AddMinutes(startedMinute),
        };

    private static string? In(string path, params ObservedSession[] live) => WorktreeSessions.Of(live, [path]).GetValueOrDefault(path);

    [Fact]
    public void A_session_in_the_worktree_or_below_it_is_its_session()
    {
        Assert.Equal("claude-code/s-1", In("/w/feat-a", Session("s-1", "/w/feat-a")));
        Assert.Equal("claude-code/s-1", In("/w/feat-a", Session("s-1", "/w/feat-a/src/app")));
        Assert.Equal("claude-code/s-1", In("/w/feat-a/", Session("s-1", "/w/feat-a")));
    }

    [Fact]
    public void A_session_elsewhere_or_with_no_known_folder_is_not()
    {
        Assert.Null(In("/w/feat-a", Session("s-1", "/w/feat-a-2"), Session("s-2", "/w"), Session("s-3", cwd: null)));
        Assert.Null(In("/w/feat-a"));
        Assert.Null(In("/", Session("s-1", "/w/feat-a")));
    }

    [Fact]
    public void Of_two_sessions_in_one_worktree_the_last_started_is_named() =>
        Assert.Equal("claude-code/s-new", In("/w/feat-a", Session("s-old", "/w/feat-a", startedMinute: 1), Session("s-new", "/w/feat-a/x", startedMinute: 9)));

    [Fact]
    public void A_session_in_a_worktree_inside_another_belongs_to_the_inner_one_only()
    {
        const string inner = "/w/feat-a/.claude/worktrees/agent-1";

        var sessions = WorktreeSessions.Of([Session("s-1", inner + "/src")], ["/w/feat-a", inner]);

        Assert.Equal("claude-code/s-1", sessions.GetValueOrDefault(inner));
        Assert.Null(sessions.GetValueOrDefault("/w/feat-a"));
    }
}
