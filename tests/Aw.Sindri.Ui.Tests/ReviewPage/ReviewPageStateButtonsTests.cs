using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Each whole-page refusal has the buttons that fit it (#3065): not found and not synced have Back and Open on GitHub and no Try again; a failed read has Try again.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageStateButtonsTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("not-found")]
    [InlineData("not-synced")]
    public async Task A_page_that_a_retry_cannot_fix_has_no_Try_again_and_Open_on_GitHub_goes_to_the_PR(string state)
    {
        _f.Refuse(state);

        var page = await _f.Opened(Token);

        Assert.Equal((false, "https://github.com/acme/api/pull/2071"), (page.ShowsTryAgain, page.PrUrl));
    }

    [Fact]
    public async Task A_failed_read_has_Try_again()
    {
        _f.Server.GoDown();

        var page = await _f.Opened(Token);

        Assert.True(page.ShowsTryAgain);
    }
}
