using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>An agent started from the New agent form ends in the pane: its own worktree can be removed from there (issue 7073).</summary>
[Lane(TestLane.Unit)]
public sealed class EndedAgentWorktreeTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The golden's tmux session as New agent starts one: "sindri-<act id>" on Sindri's own tmux server.
    private static JsonNode Listed(string? worktree, string session, string socketKind, bool ended) => AgentsPageFixture.Edited(l =>
    {
        var row = AgentsPageFixture.Row(l, "claude-code/");
        row["worktree"] = worktree;
        row["host"]!["session"] = session;
        row["host"]!["socketKind"] = socketKind;
        if (ended)
        {
            var entry = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]![0]!.DeepClone();   // why: the golden has one
            entry["session"] = row.DeepClone();
            AgentsPageFixture.Remove(l, "claude-code/");
            l["recentlyEnded"] = new JsonArray(entry);
        }
    });

    private async Task<AgentsPageViewModel> Ended(string? worktree = "../wt/oneoff-fix", string session = "sindri-abcd1234", string socketKind = "sindri", bool gone = false)
    {
        _f.Serve(Listed(worktree, session, socketKind, ended: false));
        var page = await _f.Shown(Token);
        Assert.True(page.OpenTerminalByKey(page.Groups.SelectMany(static g => g.Rows).First(static r => r.Ref.StartsWith("claude-code/", StringComparison.Ordinal)).Ref));
        _f.Serve(Listed(worktree, session, socketKind, ended: true));
        await page.Refresh(AgentsPageFixture.Url, Token);
        if (gone)
        {
            page.Terminal.SocketClosed(4016);
        }
        else
        {
            page.Terminal.FrameReceived(["bye"], dead: true);
        }

        return page;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_ended_agent_with_its_own_worktree_offers_Remove_worktree(bool gone)
    {
        var page = await Ended(gone: gone);

        Assert.Equal([TerminalCardButton.CopyResume, TerminalCardButton.RemoveWorktree], page.Terminal.CardButtons);
    }

    [Theory]
    [InlineData(null, "sindri-abcd1234", "sindri")]   // it ran in the repo's own folder
    [InlineData("../wt/mine", "main", "default")]   // the person started it
    [InlineData("../wt/mine", "sindri-abcd1234", "default")]   // the name alone proves nothing: another tmux server
    [InlineData("../wt/step", "snd-LCH-0123", "sindri")]   // a workflow's step: the workflow owns its worktree
    public async Task An_ended_agent_that_New_agent_gave_no_worktree_offers_none(string? worktree, string session, string socketKind)
    {
        var page = await Ended(worktree, session, socketKind);

        Assert.Equal([TerminalCardButton.CopyResume], page.Terminal.CardButtons);
    }

    [Fact]
    public async Task Pressing_it_removes_the_worktree_once_and_the_button_goes()
    {
        _f.Server.RemoveSessionWorktreeGate = new TaskCompletionSource();
        var page = await Ended();

        page.Terminal.Press(TerminalCardButton.RemoveWorktree);
        page.Terminal.Press(TerminalCardButton.RemoveWorktree);
        var during = page.Terminal.ActNote;
        _f.Server.RemoveSessionWorktreeGate.SetResult();
        await Said(page, Labels.TerminalWorktreeRemoved);
        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.Equal(Labels.TerminalRemovingWorktree, during);
        Assert.Equal(["abcd1234"], _f.Server.RemovedSessionWorktrees);
        Assert.Equal([TerminalCardButton.CopyResume], page.Terminal.CardButtons);
    }

    [Fact]
    public async Task A_worktree_with_changes_stays_and_the_pane_says_why()
    {
        _f.Server.RemoveSessionWorktreeError = new Error("SND-AGENT-018", ErrorKind.Conflict, "/wt/oneoff-fix has changes");
        var page = await Ended();

        page.Terminal.Press(TerminalCardButton.RemoveWorktree);
        await Said(page, "Couldn't remove the worktree. /wt/oneoff-fix has changes · SND-AGENT-018");

        Assert.Contains(TerminalCardButton.RemoveWorktree, page.Terminal.CardButtons);
    }

    [Fact]
    public async Task With_the_keyboard_the_focus_moves_to_the_button_that_is_left()
    {
        var page = await Ended();
        _ = page.Terminal.Route("F6");
        _ = page.Terminal.Route("Tab");

        _ = page.Terminal.Route("Enter");
        await Said(page, Labels.TerminalWorktreeRemoved);

        Assert.Equal((TerminalSide.Card, 0), (page.Terminal.Side, page.Terminal.FocusedButton));
        Assert.Equal("Enter to Copy resume command · F6 back to the list", page.Terminal.FooterText);
    }

    [Fact]
    public async Task An_answer_for_a_session_the_pane_left_is_not_said()
    {
        _f.Server.RemoveSessionWorktreeGate = new TaskCompletionSource();
        var page = await Ended();
        page.Terminal.Press(TerminalCardButton.RemoveWorktree);
        var other = page.Groups.SelectMany(static g => g.Rows).First().Ref;

        Assert.True(page.OpenTerminalByKey(other));
        _f.Server.RemoveSessionWorktreeGate.SetResult();
        await Task.Yield();

        Assert.Equal((other, string.Empty), (page.TerminalKey, page.Terminal.ActNote));
    }

    private static async Task Said(AgentsPageViewModel page, string note)
    {
        for (var i = 0; i < 500 && !string.Equals(page.Terminal.ActNote, note, StringComparison.Ordinal); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal(note, page.Terminal.ActNote);
    }
}
