using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>
/// The Reviews sidebar and queue: Needs My Review and My PRs, each grouped by repo with labels, decision and comment count on the row; and the viewer's repo order, folds, hidden repos and last pick,
/// which are local preferences that a second page (the app after a restart) reads back. The served list is the API's 'some' golden.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsQueueTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Headings(ReviewsPageViewModel page) => string.Join(' ', page.Repos.Select(static r => r.Repo));

    private static string Refs(ReviewsPageViewModel page) => string.Join(' ', page.Repos.SelectMany(static r => r.Rows).Select(static r => r.Ref));

    private static string Line(IEnumerable<string>? entries) => string.Join(' ', entries ?? []);

    [Fact]
    public async Task The_sidebar_has_Needs_My_Review_then_My_PRs_with_their_counts_and_the_first_is_shown()
    {
        var page = await _f.Shown(Token);

        Assert.Equal([("Needs My Review", 2, true), ("My PRs", 2, false)], page.Boards.Select(b => (b.Title, b.Count, b.IsSelected)));
        Assert.Equal("Needs My Review, 2 PRs, shown", page.Boards[0].AutomationName);
        Assert.Equal("My PRs, 2 PRs", page.Boards[1].AutomationName);
        Assert.True(page.ShowQueue);
    }

    [Fact]
    public async Task Needs_My_Review_lists_the_PRs_that_ask_for_the_owner_grouped_by_repo_A_to_Z()
    {
        var page = await _f.Shown(Token);

        Assert.Equal("acme/api acme/web", Headings(page));
        Assert.Equal("acme/api#2071", Line(page.Repos[0].Rows.Select(r => r.Ref)));
        Assert.Equal("acme/web#880", Line(page.Repos[1].Rows.Select(r => r.Ref)));
        Assert.Equal("acme/api#2071 acme/web#880", Refs(page));   // the owner's own PRs are the other entry
    }

    [Fact]
    public async Task My_PRs_lists_the_owners_own_open_PRs_grouped_by_repo()
    {
        var page = await _f.Shown(Token);

        await page.SelectBoard(ReviewBoard.MyPrs);

        Assert.Equal((ReviewBoard.MyPrs, "acme/api acme/web"), (page.SelectedBoard, Headings(page)));
        Assert.Equal("acme/api#2064 acme/web#875", Refs(page));
        Assert.Equal([false, true], page.Boards.Select(b => b.IsSelected));
    }

    [Fact]
    public async Task A_row_shows_its_labels_its_review_decision_and_its_comment_count()
    {
        var page = await _f.Shown(Token);

        var row = page.Repos[0].Rows[0];
        Assert.Equal(("bug api", "changes requested", true, "3"), (Line(row.LabelNames), row.DecisionText, row.IsChangesRequested, row.Comments));
        Assert.Contains("labels bug, api", row.AutomationName, StringComparison.Ordinal);
        Assert.Contains("changes requested", row.AutomationName, StringComparison.Ordinal);
        Assert.Contains("3 comments", row.AutomationName, StringComparison.Ordinal);
        var quiet = page.Repos[1].Rows[0];   // acme/web#880: one label, nobody gave a verdict, no comments
        Assert.Equal(("design", string.Empty, false, string.Empty), (Line(quiet.LabelNames), quiet.DecisionText, quiet.HasDecision, quiet.Comments));
    }

    [Fact]
    public async Task An_approved_PR_says_approved()
    {
        var page = await _f.Shown(Token);

        await page.SelectBoard(ReviewBoard.MyPrs);

        var row = page.Repos[0].Rows[0];   // acme/api#2064
        Assert.Equal(("approved", true, false, "1"), (row.DecisionText, row.IsApproved, row.IsChangesRequested, row.Comments));
    }

    [Fact]
    public async Task A_served_row_without_labels_decision_or_count_reads_as_none()
    {
        var list = ReviewsFixture.Golden("some");
        foreach (var row in Rows(list))
        {
            _ = row.Remove("labels");
            _ = row.Remove("commentCount");
            _ = row.Remove("decision");
        }

        _f.Serve(list);
        var page = await _f.Shown(Token);

        var shown = page.Repos[0].Rows[0];
        Assert.Equal((false, false, false), (shown.HasLabels, shown.HasDecision, shown.HasComments));
    }

    [Fact]
    public async Task The_picked_entry_with_no_PR_says_so_while_the_other_still_has_some()
    {
        var list = ReviewsFixture.Golden("some");
        list["groups"]!.AsArray().RemoveAt(0);   // nothing waits on the owner; two PRs are the owner's
        _f.Serve(list);

        var page = await _f.Shown(Token);

        Assert.Equal((true, "Nothing asks for your review right now.", string.Empty), (page.ShowBoardEmpty, page.BoardEmptyText, Headings(page)));
        Assert.Equal([0, 2], page.Boards.Select(b => b.Count));
    }

    [Fact]
    public async Task A_fold_is_kept_for_the_next_start_and_touches_only_that_entry()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.ToggleFold(page.Repos[0]);

        var next = await _f.ShownWithPreferences(Token);   // a restart: a new page over the same preferences
        Assert.Equal([true, false], next.Repos.Select(r => r.IsFolded));
        Assert.Equal("acme/api, 1 PR, folded", next.Repos[0].AutomationName);
        await next.SelectBoard(ReviewBoard.MyPrs);
        Assert.Equal([false, false], next.Repos.Select(r => r.IsFolded));   // the folds are kept per entry
        Assert.Equal("needs|acme/api", Line((await _f.Prefs.Load(Token)).ReviewsFoldedRepos));
    }

    [Fact]
    public async Task A_second_press_opens_the_heading_again()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.ToggleFold(page.Repos[0]);
        await page.ToggleFold(page.Repos[0]);

        Assert.Equal((false, string.Empty), (page.Repos[0].IsFolded, Line((await _f.Prefs.Load(Token)).ReviewsFoldedRepos)));
    }

    [Fact]
    public async Task Moving_a_repo_to_the_top_reorders_the_queue_and_survives_a_restart()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.MoveToTop("acme/web");

        Assert.Equal("acme/web acme/api", Headings(page));
        var next = await _f.ShownWithPreferences(Token);
        Assert.Equal("acme/web acme/api", Headings(next));
    }

    [Fact]
    public async Task The_order_is_shared_by_both_entries()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.MoveToTop("acme/web");
        await page.SelectBoard(ReviewBoard.MyPrs);

        Assert.Equal("acme/web acme/api", Headings(page));
    }

    [Fact]
    public async Task Dragging_one_heading_onto_another_takes_its_place()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.MoveOnto("acme/api", "acme/web");

        Assert.Equal("acme/web acme/api", Headings(page));
        Assert.Equal("acme/web acme/api", Line((await _f.Prefs.Load(Token)).ReviewsRepoOrder));
    }

    [Fact]
    public async Task Move_up_and_down_swap_neighbours()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.MoveDown("acme/api");
        Assert.Equal("acme/web acme/api", Headings(page));
        await page.MoveUp("acme/api");
        Assert.Equal("acme/api acme/web", Headings(page));
    }

    [Fact]
    public async Task Reset_puts_every_repo_back_to_A_to_Z_and_keeps_the_folds()
    {
        var page = await _f.ShownWithPreferences(Token);
        await page.MoveToTop("acme/web");
        await page.ToggleFold(page.Repos[0]);

        await page.ResetOrder();

        Assert.Equal("acme/api acme/web", Headings(page));
        var stored = await _f.Prefs.Load(Token);
        Assert.Equal((string.Empty, "needs|acme/web"), (Line(stored.ReviewsRepoOrder), Line(stored.ReviewsFoldedRepos)));
    }

    [Fact]
    public async Task A_hidden_repo_leaves_the_queue_and_comes_back_through_its_button()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.HideRepo("acme/api");

        Assert.Equal(("acme/web", "acme/api", true, "1 hidden repo"), (Headings(page), Line(page.HiddenRepos), page.HasHiddenRepos, page.HiddenText));
        var next = await _f.ShownWithPreferences(Token);
        Assert.Equal("acme/web", Headings(next));   // hidden stays hidden after a restart

        await next.UnhideRepo("acme/api");

        Assert.Equal(("acme/api acme/web", false), (Headings(next), next.HasHiddenRepos));
    }

    [Fact]
    public async Task Sidebar_counts_leave_out_the_pull_requests_of_hidden_repos()
    {
        var page = await _f.ShownWithPreferences(Token);
        var before = page.Boards[0].Count;
        var inApi = page.Repos.Single(r => r.Repo == "acme/api").Rows.Count;

        await page.HideRepo("acme/api");

        Assert.Equal(before - inApi, page.Boards[0].Count);

        await page.UnhideRepo("acme/api");

        Assert.Equal(before, page.Boards[0].Count);
    }

    [Fact]
    public async Task A_hidden_repo_stays_in_the_hidden_list_on_a_board_where_it_has_no_pull_requests()
    {
        var page = await _f.ShownWithPreferences(Token);
        await page.HideRepo("acme/api");

        await page.SelectBoard(ReviewBoard.MyPrs);

        Assert.Equal("acme/api", Line(page.HiddenRepos));
    }

    [Fact]
    public async Task The_entry_picked_last_is_the_one_shown_after_a_restart()
    {
        var page = await _f.ShownWithPreferences(Token);

        await page.SelectBoard(ReviewBoard.MyPrs);

        var next = await _f.ShownWithPreferences(Token);
        Assert.Equal(ReviewBoard.MyPrs, next.SelectedBoard);
        Assert.Equal([false, true], next.Boards.Select(b => b.IsSelected));
        Assert.Equal(UiPreferences.ReviewsMine, (await _f.Prefs.Load(Token)).ReviewsBoard);
    }

    [Fact]
    public async Task A_refresh_keeps_the_heading_objects_so_a_fold_and_focus_stay()
    {
        var page = await _f.ShownWithPreferences(Token);
        var before = page.Repos.ToList();

        await page.Refresh(ReviewsFixture.Url, Token);

        Assert.Equal(before, page.Repos, ReferenceEqualityComparer.Instance);
    }

    [Fact]
    public async Task Without_preferences_a_change_still_holds_for_the_run()
    {
        var page = await _f.Shown(Token);

        await page.MoveToTop("acme/web");
        await page.ToggleFold(page.Repos[0]);

        Assert.Equal(("acme/web acme/api", true), (Headings(page), page.Repos[0].IsFolded));
    }

    private static IEnumerable<JsonObject> Rows(JsonNode list) =>
        list["groups"]!.AsArray().SelectMany(g => g!["sections"]!.AsArray()).SelectMany(s => s!["rows"]!.AsArray()).Select(r => r!.AsObject());
}
