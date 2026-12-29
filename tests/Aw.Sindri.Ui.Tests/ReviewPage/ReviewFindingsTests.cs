using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>A review's findings on the pull request's diff (issue 6742): each under its line, the rest above the diff, from one 'pr-review' run.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFindingsTests
{
    private const string File = "src/Api/A/A.Core/X.cs";

    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewPageViewModel> Opened()
    {
        _f.Serve("full");
        var page = await _f.Opened(Token);
        await page.Findings.Work;
        return page;
    }

    // a page that keeps its Viewed marks, as the app's does
    private async Task<ReviewPageViewModel> Reopened(Preferences preferences)
    {
        _f.Serve("full");
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, preferences, clock: _f.Clock) { IsWide = true };
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        await page.Findings.Work;
        return page;
    }

    private static ReviewDiffFileViewModel FileOf(ReviewPageViewModel page) =>
        page.Diff.Groups.SelectMany(static g => g.Files).First(static f => string.Equals(f.Path, File, StringComparison.Ordinal));

    private static string[] Drawn(ReviewPageViewModel page) =>
        [.. page.Diff.Rows.Select(static (r, i) => (Row: r, At: i)).Where(static p => p.Row is ReviewDiffFindingRow)
            .Select(p => page.Diff.Rows.Take(p.At).OfType<ReviewDiffLineRow>().Last().Line.Key + " " + ((ReviewDiffFindingRow)p.Row).Finding.Reason)];

    [Fact]
    public async Task A_finding_on_a_changed_line_is_the_row_after_that_line()
    {
        var finding = ReviewFindingsRun.Finding(File, 12, "blocking", "Loses data.");
        finding["comment"] = "A field this page does not read.";
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);

        var page = await Opened();

        Assert.Equal([File + ":+12 Loses data."], Drawn(page), StringComparer.Ordinal);
        Assert.Empty(page.Findings.Above);
    }

    [Fact]
    public async Task A_newer_read_of_the_page_keeps_the_findings_on_their_lines()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "blocking", "Loses data."));
        var page = await Opened();

        await page.Reload(Token);
        await page.Findings.Work;

        Assert.Equal([File + ":+12 Loses data."], Drawn(page), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_finding_without_a_line_in_the_diff_is_listed_above_the_diff()
    {
        ReviewFindingsRun.Serve(
            _f.Server,
            "succeeded",
            findings:
            [
                ReviewFindingsRun.Finding(File, 900, "issue", "Far away."),
                ReviewFindingsRun.Finding(path: null, line: null, "suggestion", "No file."),
            ]);

        var page = await Opened();

        Assert.Empty(Drawn(page));
        Assert.Equal(["Far away.", "No file."], page.Findings.Above.Select(static f => f.Reason), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_finding_in_a_file_the_change_does_not_touch_is_listed_with_the_place_it_named()
    {
        var finding = ReviewFindingsRun.Finding(path: null, line: null, "issue", "Stale.");
        (finding["namedPath"], finding["namedLine"]) = (File, 12);
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);

        var page = await Opened();

        Assert.Empty(Drawn(page));
        Assert.Equal([File + ":12"], page.Findings.Above.Select(static f => f.Place), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Findings_of_an_older_head_are_not_drawn_on_lines()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", head: "0123456789abcdef", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Old news."));

        var page = await Opened();

        Assert.Empty(Drawn(page));
        Assert.Equal(["Old news."], page.Findings.Above.Select(static f => f.Reason), StringComparer.Ordinal);
        Assert.Contains("Made for 0123456; the pull request has newer commits", page.Findings.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_head_that_moved_while_the_review_ran_is_called_an_older_commit()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", edit: static r => r["moved"] = true, findings: ReviewFindingsRun.Finding(File, 12, "issue", "Old news."));

        var page = await Opened();

        Assert.Empty(Drawn(page));
        Assert.Contains("the pull request has newer commits", page.Findings.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_the_review_left_out_is_named_and_no_finding_is_no_clean_bill()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", edit: static r => (r["unread"], r["more"]) = (new JsonArray("src/big.cs"), 2));

        var page = await Opened();

        Assert.Contains("No finding in what was read.", page.Findings.Status, StringComparison.Ordinal);
        Assert.Contains("2 more are not shown.", page.Findings.Status, StringComparison.Ordinal);
        Assert.Contains("Files not read: src/big.cs.", page.Findings.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_says_what_a_press_turns_on_before_the_press()
    {
        var page = await Opened();

        Assert.Equal("This turns on the workflow 'Review of a pull request'. Each review costs one model call.", page.Findings.Notice);
        Assert.Empty(_f.Server.CreatedWorkflows);
        Assert.Empty(_f.Server.ActivatedWorkflows);
    }

    [Fact]
    public async Task Review_this_change_makes_the_workflow_once_and_starts_one_run()
    {
        var page = await Opened();   // no run yet: the workflow does not exist
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Off by one."));
        var gate = _f.Server.StartWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = page.Findings.Review(Token);
        var second = page.Findings.Review(Token);
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal([("pr-review", "pr-review")], _f.Server.CreatedWorkflows);
        Assert.Equal(["pr-review"], _f.Server.ActivatedWorkflows, StringComparer.Ordinal);
        var (slug, payload) = Assert.Single(_f.Server.StartedWorkflowPayloads);
        Assert.Equal(("pr-review", $$"""{"pull":"{{ReviewFindingsRun.Pull}}"}"""), (slug, payload));
        Assert.Equal([File + ":+12 Off by one."], Drawn(page), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Review_this_change_makes_a_numbered_workflow_when_pr_review_was_deleted()
    {
        var archived = JsonNode.Parse(GoldenFiles.Api("workflows-slug", "found"))!.AsObject();
        archived["archivedAt"] = "2026-01-01T00:00:00Z";
        archived["activeRevision"] = null;
        _f.Server.WorkflowAnswers["pr-review"] = new RouteAnswer(HttpStatusCode.OK, archived.ToJsonString());

        var page = await Opened();
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Off by one."));

        await page.Findings.Review(Token);

        Assert.Equal([("pr-review-2", "pr-review")], _f.Server.CreatedWorkflows);
        Assert.Equal(["pr-review-2"], _f.Server.ActivatedWorkflows, StringComparer.Ordinal);
        var (slug, payload) = Assert.Single(_f.Server.StartedWorkflowPayloads);
        Assert.Equal(("pr-review-2", $$"""{"pull":"{{ReviewFindingsRun.Pull}}"}"""), (slug, payload));
    }

    [Fact]
    public async Task A_file_marked_Viewed_says_how_many_findings_it_holds_also_after_a_reopen()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Off by one."));
        var preferences = new Preferences(new InMemoryPreferencesStore());
        var page = await Reopened(preferences);
        FileOf(page).IsViewed = true;
        Assert.Equal("1 finding", FileOf(page).FindingsNote);

        var again = await Reopened(preferences);

        Assert.True(FileOf(again).IsFolded);
        Assert.Empty(Drawn(again));
        Assert.Equal("1 finding", FileOf(again).FindingsNote);
        Assert.Contains(again.Diff.Rows, static r => r is ReviewDiffFileRow row && string.Equals(row.File.Path, File, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_cost_of_a_review_is_said_also_when_the_workflow_is_on()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded");
        _f.Server.WorkflowAnswers["pr-review"] = RouteAnswer.Api("workflows-slug", "found");

        var page = await Opened();

        Assert.Equal("Each review costs one model call.", page.Findings.Notice);
        await page.Findings.Review(Token);
        Assert.Equal("Each review costs one model call.", page.Findings.Notice);
    }

    [Fact]
    public async Task A_failed_run_says_why_and_the_diff_stays()
    {
        ReviewFindingsRun.Serve(_f.Server, "failed", error: "The model is not signed in.");

        var page = await Opened();

        Assert.Equal("The review failed: The model is not signed in.", page.Findings.Status);
        Assert.Contains(page.Diff.Rows, static r => r.Kind == ReviewDiffRowKind.Line);
        Assert.True(page.Findings.CanReview);
    }

    [Fact]
    public async Task A_reload_while_a_review_runs_keeps_the_button_off()
    {
        ReviewFindingsRun.Serve(_f.Server, "running");
        _f.Server.WorkflowAnswers["pr-review"] = RouteAnswer.Api("workflows-slug", "found");
        var page = await _f.Opened(Token);
        var gate = _f.Server.ReviewPageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var reload = page.Reload(Token);

        Assert.False(page.Findings.CanReview);
        _ = page.Findings.Review(Token);
        Assert.Empty(_f.Server.StartedWorkflows);
        gate.SetResult();
        await reload;
        Assert.False(page.Findings.CanReview);
        await Ends(page);
    }

    [Fact]
    public async Task A_review_ends_on_the_old_page_when_the_newer_read_fails()
    {
        ReviewFindingsRun.Serve(_f.Server, "running");
        var page = await _f.Opened(Token);
        _f.Server.ReviewPageAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-REVIEW-503", "github can't be reached");

        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);

        Assert.Equal(ReviewPageState.Ready, page.State);
        await Ends(page);
    }

    // The run under watch succeeds, and the next poll shows it.
    private async Task Ends(ReviewPageViewModel page)
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Off by one."));
        _f.Clock.Advance(TimeSpan.FromSeconds(2));
        await page.Findings.Work;
        Assert.DoesNotContain("running", page.Findings.Status, StringComparison.Ordinal);
        Assert.Equal("1 finding", FileOf(page).FindingsNote);
    }
}
