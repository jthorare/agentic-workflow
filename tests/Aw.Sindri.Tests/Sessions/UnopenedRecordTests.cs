using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>Issue 6989: a session record Sindri can't open is a named problem beside the records it did read, never a reason to show their old state.</summary>
public sealed class UnopenedRecordTests
{
    private const string Id = "aaaaaaaa-0000-4000-8000-000000000010";
    private readonly CollectorHarness _c = new();

    private async Task<SessionSnapshot> PassWith(string status, int unopenedPid)
    {
        _ = _c.Fake.With(Proc(10, 1, "claude", argv0: "claude", ticks: 100), cwd: "/w/api");
        _ = _c.Records.With(new ClaudeRecord(10, "100") { Session = SessionId.From(Id), Kind = "interactive", Cwd = "/w/api", Status = status, StatusUpdatedAt = _c.Now })
            .With(new ClaudeRecord(unopenedPid, ProcStart: null) { Unopened = "/h/.claude/sessions/x.json" });
        _ = await _c.Pass();
        return _c.Snapshot.Current!;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_other_agents_show_this_passs_state_and_the_row_names_the_file()
    {
        var now = await PassWith("busy", unopenedPid: 0);

        Assert.Equal(SessionState.Running, Assert.Single(now.Sessions).State);
        var row = Assert.Single(now.Problems);
        Assert.Equal(("claude-records", "SND-SESSION-001"), (row.Source, row.Code));
        Assert.Contains("/h/.claude/sessions/x.json", row.Text, StringComparison.Ordinal);
    }

    // why no terminal: a headless agent (claude -p) is listed only through its record, so with that unread nothing shows it works in the tree
    [Fact, Trait("Lane", "unit")]
    public async Task A_worktree_stays_when_the_unread_record_may_be_the_one_of_its_agent()
    {
        _ = _c.Fake.With(Proc(10, 1, "claude", argv0: "claude", tty: 0, ticks: 100), cwd: "/w/api");
        _ = _c.Records.With(new ClaudeRecord(10, ProcStart: null) { Unopened = "/h/.claude/sessions/10.json" });
        _ = await _c.Pass();

        var kept = new WorktreeAgents(_c.Snapshot, new FakeRepoScanTree().Folder("/w/api"), _c.Base.Clock).In("/w/api");

        Assert.Empty(_c.Snapshot.Current!.Sessions);
        Assert.Contains("/h/.claude/sessions/10.json", kept, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_left_by_a_process_that_is_gone_is_no_problem() =>
        Assert.Empty((await PassWith("busy", unopenedPid: 999)).Problems);
}
