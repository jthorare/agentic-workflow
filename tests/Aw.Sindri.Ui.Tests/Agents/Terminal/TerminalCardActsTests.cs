using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>The card's buttons, pressed: each does its work on the server or the clipboard, or the pane says why not (issue 6404).</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalCardActsTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TerminalViewViewModel Cannot(string resume = "")
    {
        var view = new TerminalViewViewModel(_f.Clock, isMac: false)
        {
            Acts = new TerminalCardActs(TerminalCardActs.Rex(_f.Server, static () => AgentsPageFixture.Url), _f.Clipboard),
        };
        view.Open(new TerminalTarget { Key = "claude-code/warp", Name = "warp", Kind = TerminalKind.Listed, CanAttach = false, ResumeCommand = resume }, TerminalOpenIntent.Look);
        return view;
    }

    [Fact]
    public void Jump_to_it_asks_Rex_for_the_session()
    {
        var view = Cannot();

        view.Press(TerminalCardButton.Jump);

        Assert.Contains("focus-session claude-code/warp", _f.Server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal(string.Empty, view.ActNote);
    }

    [Fact]
    public void A_jump_that_Rex_refuses_says_why()
    {
        _f.Server.FocusRexError = new Kernel.Error("SND-BOARD-005", Kernel.ErrorKind.Unavailable, "Rex can't focus it");
        var view = Cannot();

        view.Press(TerminalCardButton.Jump);

        Assert.StartsWith("Couldn't open it in Rex. ", view.ActNote, StringComparison.Ordinal);
    }

    [Fact]
    public void Copy_resume_command_puts_it_on_the_clipboard()
    {
        var view = Cannot(resume: "claude --resume warp");

        view.Press(TerminalCardButton.CopyResume);

        Assert.Equal(("claude --resume warp", "Copied"), (_f.Clipboard.Text, view.ActNote));
    }

    [Fact]
    public void A_clipboard_that_refuses_is_said()
    {
        _f.Clipboard.Refuse = true;
        var view = Cannot(resume: "claude --resume warp");

        view.Press(TerminalCardButton.CopyResume);

        Assert.Equal("Couldn't copy it.", view.ActNote);
    }

    [Fact]
    public async Task On_the_Agents_page_both_buttons_work_on_the_row_the_pane_shows()
    {
        _f.Serve("fixture-three-providers");
        var page = await _f.Shown(Token);
        var row = page.Groups.SelectMany(static g => g.Rows).First(static r => r.Row.Host.Pane is not { Length: > 0 });
        Assert.True(page.OpenTerminalByKey(row.Ref));

        page.Terminal.Press(TerminalCardButton.Jump);
        var jumps = _f.Server.BoardCallLog.ToList();

        // The session ends: only then does the server say how to resume it.
        _f.Serve(AgentsPageFixture.Edited(l =>
        {
            var ended = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]![0]!.DeepClone();
            ended["session"] = AgentsPageFixture.Row(l, row.Ref).DeepClone();
            ended["resume"] = new System.Text.Json.Nodes.JsonArray("claude", "--resume", "x");
            AgentsPageFixture.Remove(l, row.Ref);
            l["recentlyEnded"] = new System.Text.Json.Nodes.JsonArray(ended);
        }));
        await page.Refresh(AgentsPageFixture.Url, Token);
        page.Terminal.SocketClosed(4016);
        Assert.Contains(TerminalCardButton.CopyResume, page.Terminal.CardButtons);
        page.Terminal.Press(TerminalCardButton.CopyResume);

        Assert.Contains("focus-session " + row.Ref, jumps, StringComparer.Ordinal);
        Assert.Equal("cd /work/api/.claude/worktrees/ideas && claude --resume x", _f.Clipboard.Text);   // the golden's ended session ran in that folder (#6565)
    }
}
