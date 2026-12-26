using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using static Aw.Sindri.Ui.Tests.Agents.Page.AgentsPageFixture;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The Agents page's empty, unavailable, unreadable, stale and problem state buttons (#3058).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsStateButtonsTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Empty_agents_page_offers_Workflows_button_and_raises_WorkflowsRequested()
    {
        _f.Serve("empty");
        var page = await _f.Shown(Token);
        var asked = 0;
        page.WorkflowsRequested += (_, _) => asked++;

        Assert.True(page.ShowsWorkflowsLink);
        Assert.Equal(Labels.AgentsGoToWorkflows, page.WorkflowsLinkText);
        page.RequestWorkflows();
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task Filtered_empty_agents_page_offers_Clear_filters_not_Workflows()
    {
        var page = await _f.Shown(Token);

        page.FilterProvider("Codex");
        page.FilterState("idle");

        Assert.True(page.ShowsClearFilters);
        Assert.False(page.ShowsWorkflowsLink);
    }

    [Fact]
    public async Task Unreadable_agents_page_raises_Restart_Requested_hides_stale_retry_and_reflects_shell_state()
    {
        _f.Server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, "not json");
        var page = await _f.Shown(Token);
        var asked = 0;
        page.Restart.Requested += (_, _) => asked++;

        page.Restart.Sync(canStart: true, restarting: false, string.Empty);
        page.Restart.Request();

        Assert.Equal((true, false, true, true, 1), (page.IsUnreadable, page.ShowStaleRetry, page.Restart.CanShow, page.Restart.CanRestart, asked));

        page.Restart.Sync(canStart: true, restarting: true, string.Empty);
        Assert.False(page.Restart.CanRestart);

        page.Restart.Sync(canStart: true, restarting: false, "Runs are still open. Restart again when they have ended.");
        Assert.Equal((true, "Runs are still open. Restart again when they have ended."), (page.Restart.HasProblem, page.Restart.Problem));
    }

    [Fact]
    public async Task Stale_agents_page_retry_reads_the_list_again()
    {
        var page = await _f.Shown(Token);
        _f.Server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-TEST-500", "boom");
        await page.Refresh(Url, Token);
        Assert.Equal((true, true), (page.IsStale, page.ShowStaleRetry));

        _f.Server.SessionAnswer = null;
        await page.Retry(Token);

        Assert.Equal((false, false, 3), (page.IsStale, page.ShowStaleRetry, page.Groups.Count));
    }

    [Fact]
    public async Task Unavailable_collector_reasons_retry_the_list()
    {
        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "disabled");
        var page = await _f.Shown(Token);
        Assert.True(page.IsUnavailable);

        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "proc-unreadable");
        await page.Refresh(Url, Token);
        Assert.True(page.IsUnavailable);

        _f.Server.SessionAnswer = null;
        await page.Retry(Token);
        Assert.Equal((false, 3), (page.IsUnavailable, page.Groups.Count));
    }
}
