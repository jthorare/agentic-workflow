using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>The session in the pane ends (issue 6513): the pane stays on it, so the list's highlight must not move to a session that still runs.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPaneEndedSelectionTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The pane is open on the first row; the next read no longer has that session, and lists it under "Recently ended" when asked to.
    private async Task<(AgentsPageViewModel Page, string Ended)> EndedInThePane(bool foldOpen)
    {
        _f.Serve("fixture-three-providers");
        var page = await _f.Shown(Token);
        var row = page.Groups.SelectMany(static g => g.Rows).First();
        Assert.True(page.OpenTerminalByKey(row.Ref));
        if (foldOpen)
        {
            page.ToggleEnded();
        }

        _f.Serve(AgentsPageFixture.Edited(l =>
        {
            var ended = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]![0]!.DeepClone();   // why: the golden has one
            ended["session"] = AgentsPageFixture.Row(l, row.Ref).DeepClone();
            AgentsPageFixture.Remove(l, row.Ref);
            l["recentlyEnded"] = new JsonArray(ended);
        }));
        await page.Refresh(AgentsPageFixture.Url, Token);
        return (page, row.Ref);
    }

    [Fact]
    public async Task No_live_row_takes_the_highlight_when_the_session_in_the_pane_ends()
    {
        var (page, ended) = await EndedInThePane(foldOpen: false);

        Assert.Equal(ended, page.TerminalKey);
        Assert.Null(page.SelectedKey);
        Assert.DoesNotContain(page.Groups.SelectMany(static g => g.Rows), static r => r.IsSelected);
    }

    [Fact]
    public async Task The_highlight_goes_to_the_ended_row_when_Recently_ended_is_open()
    {
        var (page, ended) = await EndedInThePane(foldOpen: true);

        Assert.Equal((ended, "ended/" + ended), (page.TerminalKey, page.SelectedKey));
        Assert.DoesNotContain(page.Groups.SelectMany(static g => g.Rows), static r => r.IsSelected);
        Assert.True(Assert.Single(page.Ended).IsSelected);
    }

    [Fact]
    public async Task The_highlight_stays_off_the_live_rows_on_the_reads_that_follow()
    {
        var (page, ended) = await EndedInThePane(foldOpen: false);

        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.Equal(ended, page.TerminalKey);
        Assert.Null(page.SelectedKey);
    }
}
