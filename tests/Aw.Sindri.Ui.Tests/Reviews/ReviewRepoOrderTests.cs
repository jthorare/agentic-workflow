using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>The order of the repo headings in the Reviews queue: the viewer's order first, the repos they never placed A to Z, and each move returns the whole new order.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewRepoOrderTests
{
    private static readonly string[] _repos = ["acme/web", "acme/api", "acme/docs", "zeta/app"];

    private static string Line(IEnumerable<string> repos) => string.Join(' ', repos);

    private static IReadOnlyList<string> Alphabetical() => ReviewRepoOrder.Arrange(_repos, []);

    [Fact]
    public void With_no_saved_order_the_repos_run_A_to_Z() =>
        Assert.Equal("acme/api acme/docs acme/web zeta/app", Line(Alphabetical()));

    [Fact]
    public void The_saved_order_comes_first_and_a_repo_never_placed_follows_A_to_Z() =>
        Assert.Equal("zeta/app acme/web acme/api acme/docs", Line(ReviewRepoOrder.Arrange(_repos, ["zeta/app", "acme/web"])));

    [Fact]
    public void A_saved_repo_with_no_PR_now_is_skipped_and_kept_for_when_it_returns()
    {
        string[] saved = ["gone/repo", "acme/web"];

        var arranged = ReviewRepoOrder.Arrange(_repos, saved);

        Assert.Equal("acme/web acme/api acme/docs zeta/app", Line(arranged));
        Assert.Equal("acme/web acme/api acme/docs zeta/app gone/repo", Line(ReviewRepoOrder.Keep(arranged, saved)));
    }

    [Fact]
    public void Move_to_top_puts_the_repo_first_and_leaves_the_rest_in_order() =>
        Assert.Equal("zeta/app acme/api acme/docs acme/web", Line(ReviewRepoOrder.ToTop(Alphabetical(), "zeta/app")));

    [Fact]
    public void Move_up_and_down_swap_with_the_next_repo_that_shows()
    {
        var arranged = Alphabetical();   // api, docs, web, zeta; docs is hidden

        Assert.Equal("acme/web acme/docs acme/api zeta/app", Line(ReviewRepoOrder.Up(arranged, "acme/web", static r => !string.Equals(r, "acme/docs", StringComparison.Ordinal))));   // web passes the hidden docs and swaps with api
        Assert.Equal("acme/web acme/docs acme/api zeta/app", Line(ReviewRepoOrder.Down(arranged, "acme/api", static r => !string.Equals(r, "acme/docs", StringComparison.Ordinal))));
    }

    [Fact]
    public void Move_up_on_the_first_repo_and_down_on_the_last_change_nothing()
    {
        var arranged = Alphabetical();

        Assert.Equal(Line(arranged), Line(ReviewRepoOrder.Up(arranged, "acme/api", static _ => true)));
        Assert.Equal(Line(arranged), Line(ReviewRepoOrder.Down(arranged, "zeta/app", static _ => true)));
    }

    [Fact]
    public void A_heading_dragged_down_lands_below_the_target_and_dragged_up_lands_above_it()
    {
        var arranged = Alphabetical();   // api, docs, web, zeta

        Assert.Equal("acme/docs acme/web acme/api zeta/app", Line(ReviewRepoOrder.Onto(arranged, "acme/api", "acme/web")));
        Assert.Equal("acme/api zeta/app acme/docs acme/web", Line(ReviewRepoOrder.Onto(arranged, "zeta/app", "acme/docs")));
    }

    [Fact]
    public void Dropping_a_heading_on_itself_or_on_an_unknown_repo_changes_nothing()
    {
        var arranged = Alphabetical();

        Assert.Equal(Line(arranged), Line(ReviewRepoOrder.Onto(arranged, "acme/api", "acme/api")));
        Assert.Equal(Line(arranged), Line(ReviewRepoOrder.Onto(arranged, "acme/api", "nobody/none")));
    }

    [Fact]
    public void A_move_on_one_board_leaves_repos_only_the_other_board_shows_where_they_were()
    {
        string[] whole = ["c/c", "a/a", "b/b"];   // one board shows a/a and b/b, the other c/c and a/a
        var moved = ReviewRepoOrder.ToTop(["a/a", "b/b"], "b/b");

        var order = ReviewRepoOrder.Place(whole, moved);

        Assert.Equal("c/c b/b a/a", Line(order));
        Assert.Equal("c/c a/a", Line(ReviewRepoOrder.Arrange(["c/c", "a/a"], order)));
    }
}
