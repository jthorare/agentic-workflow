using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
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
}
