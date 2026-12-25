using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using static Aw.Sindri.Ui.Tests.Agents.Page.AgentsPageFixture;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The empty Agents page offers a Start an agent action with the N shortcut hint (#4001).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsEmptyStartTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Empty_page_offers_a_Start_an_agent_action_with_the_N_shortcut_hint()
    {
        _f.Serve("empty");
        var page = await _f.Shown(Token);
        var requested = false;
        page.NewAgentRequested += (_, _) => requested = true;

        page.RequestNewAgent();

        Assert.Equal((true, true, false), (page.IsEmpty, page.ShowsStartAgent, page.ShowsClearFilters));
        Assert.Equal(Labels.StartAgent, page.StartAgentText);
        Assert.Contains("(N)", page.StartAgentText, StringComparison.Ordinal);
        Assert.True(requested);
    }

    [Fact]
    public async Task Filtered_empty_list_shows_Clear_filters_not_Start_an_agent()
    {
        var page = await _f.Shown(Token);

        page.FilterProvider("Codex");
        page.FilterState("idle");

        Assert.Equal((true, true, false), (page.IsEmpty, page.ShowsClearFilters, page.ShowsStartAgent));
    }

    [Fact]
    public async Task Non_empty_and_unavailable_lists_hide_Start_an_agent()
    {
        var page = await _f.Shown(Token);
        Assert.False(page.ShowsStartAgent);

        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "disabled");
        await page.Refresh(Url, Token);

        Assert.False(page.ShowsStartAgent);
    }
}
