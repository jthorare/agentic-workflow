using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>A retry from the Agents page always asks the server again, whatever the list row says at that moment (#6438).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageRetryTests
{
    private const string Ref = "claude-code/aaaaaaaa-0000-4000-8000-000000000001";

    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_retry_asks_the_server_when_the_row_has_lost_its_pane()
    {
        var (page, socket) = await Opened(4017);
        await Reaches(page, TerminalState.CantTell);
        await Listed(page, WithoutPane);

        page.Terminal.RetryNow();

        Assert.Equal([Ref, Ref], socket.Connected);
    }

    [Fact]
    public async Task A_retry_asks_the_server_when_the_row_is_no_longer_live_and_Gone_offers_the_resume_command()
    {
        var (page, socket) = await Opened(4017);
        await Reaches(page, TerminalState.CantTell);
        await Listed(page, Ended);
        socket.EndsWith = 4016;

        page.Terminal.RetryNow();
        await Reaches(page, TerminalState.Gone);

        Assert.Equal([Ref, Ref], socket.Connected);
        Assert.Equal((TerminalState.Gone, true), (page.Terminal.State, page.Terminal.CanCopyResume));
    }

    [Fact]
    public async Task A_tmux_row_without_a_pane_asks_the_server_and_says_it_can_not_tell_yet()
    {
        var socket = new FakeTerminalConnector { Script = [], EndsWith = 4017 };
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await Listed(page, WithoutPane);

        Assert.True(page.OpenTerminalByKey(Ref));
        await Reaches(page, TerminalState.CantTell);

        Assert.Equal(TerminalState.CantTell, page.Terminal.State);
        Assert.Equal([Ref], socket.Connected);
    }

    private async Task<(AgentsPageViewModel Page, FakeTerminalConnector Socket)> Opened(int closesWith)
    {
        var socket = new FakeTerminalConnector { Script = [], EndsWith = closesWith };
        var page = new AgentsPageViewModel(_f.Server, _f.Clipboard, _f.Clock, _f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        Assert.True(page.OpenTerminalByKey(Ref));
        return (page, socket);
    }

    private async Task Listed(AgentsPageViewModel page, Action<JsonObject> edit)
    {
        _f.Serve(AgentsPageFixture.Edited(edit));
        await page.Refresh(AgentsPageFixture.Url, Token);
    }

    private static void WithoutPane(JsonObject list) => AgentsPageFixture.Row(list, "claude-code")["host"]!["pane"] = null; // why: every row has a host

    private static void Ended(JsonObject list)
    {
        var ended = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]!.DeepClone(); // why: the golden is a JSON document
        AgentsPageFixture.Remove(list, "claude-code");
        list["recentlyEnded"] = ended;
    }

    private static async Task Reaches(AgentsPageViewModel page, TerminalState state)
    {
        for (var i = 0; i < 200 && page.Terminal.State != state; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal(state, page.Terminal.State);
    }
}
