using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>Back from a review page (issue 2980): the list puts the focus on the row read last, or on the next one of its old order that is still there.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsPlaceTests
{
    private readonly ReviewsFixture _f = new();

    [Theory]
    [InlineData("acme/web", 880, "acme/web#880")]
    [InlineData("acme/gone", 1, "acme/web#880")]
    public async Task The_place_is_the_row_read_last_or_the_next_one_that_is_still_listed(string repo, int number, string expected)
    {
        var page = await _f.Shown(TestContext.Current.CancellationToken);
        string? asked = null;
        page.PlaceAsked += (_, e) => asked = e.Ref;

        page.ShowPlace([("acme/api", 2071), ("acme/gone", 1), ("acme/web", 880)], repo, number);

        Assert.Equal(expected, asked);
    }

    [Fact]
    public async Task A_last_row_that_left_the_list_gives_the_one_before_it()
    {
        var page = await _f.Shown(TestContext.Current.CancellationToken);
        string? asked = null;
        page.PlaceAsked += (_, e) => asked = e.Ref;

        page.ShowPlace([("acme/api", 2071), ("acme/gone", 1)], "acme/gone", 1);

        Assert.Equal("acme/api#2071", asked);
    }
}
