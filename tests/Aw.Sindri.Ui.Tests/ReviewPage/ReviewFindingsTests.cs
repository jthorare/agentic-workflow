using Aw.Kernel.Testing;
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

    private static string[] Drawn(ReviewPageViewModel page) =>
        [.. page.Diff.Rows.Select(static (r, i) => (Row: r, At: i)).Where(static p => p.Row is ReviewDiffFindingRow)
            .Select(p => ((ReviewDiffLineRow)page.Diff.Rows[p.At - 1]).Line.Key + " " + ((ReviewDiffFindingRow)p.Row).Finding.Reason)];

    [Fact]
    public async Task A_finding_on_a_changed_line_is_the_row_after_that_line()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "blocking", "Loses data."));

        var page = await Opened();

        Assert.Equal([File + ":+12 Loses data."], Drawn(page), StringComparer.Ordinal);
        Assert.Empty(page.Findings.Above);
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
    public async Task Findings_of_an_older_head_are_not_drawn_on_lines()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", head: "0123456789abcdef", findings: ReviewFindingsRun.Finding(File, 12, "issue", "Old news."));

        var page = await Opened();

        Assert.Empty(Drawn(page));
        Assert.Equal(["Old news."], page.Findings.Above.Select(static f => f.Reason), StringComparer.Ordinal);
        Assert.Contains("Made for 0123456; the pull request has newer commits", page.Findings.Status, StringComparison.Ordinal);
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
        var started = Assert.Single(_f.Server.StartedWorkflowPayloads);
        Assert.Equal(("pr-review", $$"""{"pull":"{{ReviewFindingsRun.Pull}}"}"""), (started.Slug, started.Payload));
        Assert.Equal([File + ":+12 Off by one."], Drawn(page), StringComparer.Ordinal);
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
}
