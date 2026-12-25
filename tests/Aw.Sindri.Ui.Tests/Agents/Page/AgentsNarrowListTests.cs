using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The list's narrow layout (issue 6566): under 480 px, which is the list beside an open terminal, the page drops the captions and every row is told to keep its name.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsNarrowListTests
{
    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(56, true)]
    [InlineData(360, true)]
    [InlineData(480, false)]
    [InlineData(1280, false)]
    public async Task Under_480_px_the_page_and_its_rows_are_narrow(double width, bool narrow)
    {
        _f.Serve("recently-ended");
        var page = await _f.Shown(Token);

        page.Resize(width);

        Assert.Equal((narrow, !narrow), (page.IsNarrow, page.HasColumns));
        Assert.Equal([narrow], page.Groups.SelectMany(static g => g.Rows).Select(static r => r.IsNarrow));
        Assert.Equal([narrow], page.Ended.Select(static e => e.IsNarrow));
    }

    [Fact]
    public async Task Rows_that_arrive_in_a_narrow_list_are_narrow_and_widen_with_it()
    {
        _f.Serve("recently-ended");
        var page = _f.Page();
        page.SetShown(shown: true);
        page.Resize(360);

        await page.Refresh(AgentsPageFixture.Url, Token);
        var arrived = (page.Groups.SelectMany(static g => g.Rows).Single().IsNarrow, page.Ended.Single().IsNarrow);
        page.Resize(1280);

        Assert.Equal((true, true), arrived);
        Assert.Equal((false, false, true), (page.Groups.SelectMany(static g => g.Rows).Single().IsNarrow, page.Ended.Single().IsNarrow, page.HasColumns));
    }
}
