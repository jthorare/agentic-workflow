using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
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
    [InlineData("../wt/api", "sindri-api", "sindri")]   // a lane of a team called sindri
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
    public void An_answer_for_a_session_the_pane_left_is_not_said()
    {
        var answer = new TaskCompletionSource<string?>();
        var view = new TerminalViewViewModel(_f.Clock, isMac: false)
        {
            Acts = new TerminalCardActs(static (_, _) => Task.FromResult<string?>(null), WorktreeOf: static _ => "abcd1234", RemoveWorktree: (_, _) => answer.Task),
        };
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(syncContext: null);   // why: the answer is then taken inside SetResult, so nothing is left to wait for
        try
        {
            view.Open(TerminalFixture.Lane(), TerminalOpenIntent.Look);
            view.SessionEnded();
            view.Press(TerminalCardButton.RemoveWorktree);
            view.SwitchTo(TerminalFixture.Listed());
            view.SessionEnded();
            var before = view.CanRemoveWorktree;
            answer.SetResult("it has changes");

            Assert.Equal((false, true, string.Empty), (before, view.CanRemoveWorktree, view.ActNote));   // the answer was taken: the button is back
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    [Fact]
    public async Task The_button_comes_when_the_list_learns_that_the_agent_ended()
    {
        _f.Serve(Listed("../wt/oneoff-fix", "sindri-abcd1234", "sindri", ended: false));
        var page = await _f.Shown(Token);
        Assert.True(page.OpenTerminalByKey(page.Groups.SelectMany(static g => g.Rows).First(static r => r.Ref.StartsWith("claude-code/", StringComparison.Ordinal)).Ref));
        page.Terminal.FrameReceived(["bye"], dead: true);
        var before = page.Terminal.CardButtons;
        var drawn = new List<string?>();
        page.Terminal.PropertyChanged += (_, e) => drawn.Add(e.PropertyName);

        _f.Serve(Listed("../wt/oneoff-fix", "sindri-abcd1234", "sindri", ended: true));
        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.Empty(before);
        Assert.Contains(TerminalCardButton.RemoveWorktree, page.Terminal.CardButtons);
        Assert.Contains(nameof(TerminalViewViewModel.CardButtonItems), drawn, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_keys_go_back_to_the_list_when_the_session_list_becomes_unavailable()
    {
        var page = await Ended();
        _ = page.Terminal.Route("F6");

        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "disabled");
        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.True(page.IsUnavailable);
        Assert.Equal((TerminalSide.List, TerminalKeyRoute.Page), (page.Terminal.Side, page.Terminal.Route("Enter")));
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
