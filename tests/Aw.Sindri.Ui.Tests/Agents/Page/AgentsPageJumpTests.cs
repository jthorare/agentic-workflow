using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>Agents page Jump (O): focus the session's terminal, else copy the attach command (#3023).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageJumpTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<AgentsPageViewModel> Shown()
    {
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        return page;
    }

    [Fact]
    public async Task O_on_a_live_row_focuses_its_terminal_and_shows_the_outcome()
    {
        _f.Server.FocusBody = (_, _, _) => new RouteAnswer(HttpStatusCode.OK, """{"outcome":"focused","method":"warp","text":"Brought Warp forward","copy":null}""");
        var page = await Shown();
        _ = page.Press("J");

        var jumped = await page.JumpSelected(Token);

        Assert.True(jumped);
        Assert.Equal((1, page.SelectedKey, "Brought Warp forward"), (_f.Server.FocusCalls, _f.Server.LastFocusRef, page.ActionNotice));
        Assert.Null(_f.Clipboard.Text);
    }

    [Fact]
    public async Task O_copies_the_attach_command_and_says_so_when_focus_cannot_raise_the_terminal()
    {
        _f.Server.FocusBody = (_, _, _) => new RouteAnswer(HttpStatusCode.OK, """{"outcome":"copy","method":"none","text":"Copy the attach command","copy":["tmux","-S","/tmp/tmux-1000/default","attach","-t","=main"]}""");
        var page = await Shown();
        _ = page.Press("J");

        var jumped = await page.JumpSelected(Token);

        Assert.True(jumped);
        Assert.Equal("tmux -S /tmp/tmux-1000/default attach -t '=main'", _f.Clipboard.Text);
        Assert.Contains("Copied", page.ActionNotice, StringComparison.OrdinalIgnoreCase);
    }
}
