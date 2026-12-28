using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Agents.Page.AgentsPageFixture;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The Agents page right after a restart, before the server has read its list: it waits, and calls nothing a fault.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageNotReadTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_list_not_read_yet_keeps_the_rows_and_says_it_is_reading()
    {
        var page = await _f.Shown(Token);
        var rows = page.Groups.SelectMany(g => g.Rows).Count();
        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "not-read-yet");

        await page.Refresh(Url, Token);

        Assert.Equal(rows, page.Groups.SelectMany(g => g.Rows).Count());
        Assert.Equal((true, "Reading the agent list…"), (page.IsReading, page.ReadingText));
        Assert.Equal((false, false, false), (page.IsUnavailable, page.IsStale, page.HasProblems));
    }

    [Fact]
    public async Task A_first_read_of_a_list_not_read_yet_waits()
    {
        _f.Server.SessionAnswer = RouteAnswer.Problem("sessions", "not-read-yet");

        var page = await _f.Shown(Token);

        Assert.Equal((true, "Reading the agent list…", false), (page.IsReading, page.ReadingText, page.IsUnavailable));
    }
}
