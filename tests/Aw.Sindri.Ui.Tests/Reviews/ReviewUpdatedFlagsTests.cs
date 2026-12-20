using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>The Reviews queue's updated flags (#5525 R2): a PR the viewer opened whose head moved gets a dot, its repo heading counts it, and opening it clears the flag. A PR never opened is never flagged.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewUpdatedFlagsTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReviewRowViewModel First(ReviewsPageViewModel page) => page.Repos[0].Rows[0];

    [Fact]
    public async Task A_PR_the_viewer_never_opened_is_not_flagged()
    {
        var page = await _f.ShownWithPreferences(Token);

        Assert.All(page.Repos.SelectMany(static r => r.Rows), static r => Assert.False(r.IsUpdated));
        Assert.All(page.Repos, static r => Assert.Equal((0, string.Empty), (r.UpdatedCount, r.UpdatedText)));
    }

    [Fact]
    public async Task A_PR_opened_at_an_older_head_gets_a_dot_and_its_repo_heading_counts_it()
    {
        var page = await _f.ShownWithPreferences(Token);
        var row = First(page);

        await page.MarkSeen(row.Repo, row.Number, "0000000000000000000000000000000000000000");

        Assert.Equal((true, 1, "1 updated"), (row.IsUpdated, page.Repos[0].UpdatedCount, page.Repos[0].UpdatedText));
        Assert.EndsWith("updated since you opened it", row.AutomationName, StringComparison.Ordinal);
        Assert.Contains("1 updated", page.Repos[0].AutomationName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opening_the_PR_at_its_current_head_clears_the_flag_and_the_count()
    {
        var page = await _f.ShownWithPreferences(Token);
        var row = First(page);
        await page.MarkSeen(row.Repo, row.Number, "0000000000000000000000000000000000000000");

        await page.MarkSeen(row.Repo, row.Number, row.HeadSha!);

        Assert.Equal((false, 0, string.Empty), (row.IsUpdated, page.Repos[0].UpdatedCount, page.Repos[0].UpdatedText));
    }

    [Fact]
    public async Task The_opened_head_is_kept_so_the_flag_is_there_after_a_restart()
    {
        var page = await _f.ShownWithPreferences(Token);
        var row = First(page);
        await page.MarkSeen(row.Repo, row.Number, "0000000000000000000000000000000000000000");
        await _f.Prefs.Flush();

        var restarted = await _f.ShownWithPreferences(Token);

        Assert.True(First(restarted).IsUpdated);
    }

    [Fact]
    public void Seeing_a_PR_again_moves_it_to_the_newest_end_of_the_list()
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal) { ["a#1"] = "h1", ["b#2"] = "h2", ["c#3"] = "h3" };

        var next = ReviewsPageViewModel.WithSeen(all, "a#1", "h9");

        Assert.Equal(["b#2", "c#3", "a#1"], next.Keys, StringComparer.Ordinal);
        Assert.Equal("h9", next["a#1"]);
    }
}
