using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>A person posts a finding as a comment on its line, changes its words first, or dismisses it (issue 6742).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFindingActionTests
{
    private const string File = "src/Api/A/A.Core/X.cs";
    private const string Why = "Loses data.";

    private readonly ReviewPageFixture _f = new();
    private readonly Preferences _preferences = new(new InMemoryPreferencesStore());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Post_sends_the_findings_comment_on_its_line()
    {
        var finding = ReviewFindingsRun.Finding(File, 12, "blocking", Why);
        finding["comment"] = "This loses the second write.";
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);
        var page = await Opened();

        await page.Findings.Post(Placed(page), Token);

        Assert.Equal(new ReviewFindingSend(ReviewFindingsRun.Head, File, 12, "This loses the second write.", Why), Assert.Single(_f.Server.FindingSends));
        Assert.True(Placed(page).IsPosted);
        Assert.False(Placed(page).CanPost);
    }

    [Fact]
    public async Task Without_a_comment_the_text_is_posted_and_an_edit_replaces_it()
    {
        Serve();
        var page = await Opened();
        var finding = Placed(page);
        Assert.Equal(Why, finding.Draft);

        finding.Draft = "Said by me.";
        await page.Findings.Post(finding, Token);

        var sent = Assert.Single(_f.Server.FindingSends);
        Assert.Equal(("Said by me.", Why), (sent.Text, sent.Finding));
    }

    [Fact]
    public async Task A_second_press_while_one_posts_sends_nothing()
    {
        Serve();
        var page = await Opened();
        var gate = _f.Server.ReviewFindingGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = page.Findings.Post(Placed(page), Token);
        var second = page.Findings.Post(Placed(page), Token);
        gate.SetResult();
        await Task.WhenAll(first, second);
        await page.Findings.Post(Placed(page), Token);

        _ = Assert.Single(_f.Server.FindingSends);
    }

    [Fact]
    public async Task A_post_that_fails_says_why_and_can_be_pressed_again()
    {
        Serve();
        var page = await Opened();
        _f.Server.ReviewFindingAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.Conflict, "SND-REVIEW-010", "Not posted: the pull request has newer commits");

        await page.Findings.Post(Placed(page), Token);

        Assert.True(Placed(page).CanPost);
        Assert.Equal("Not posted: the pull request has newer commits", Placed(page).PostNote);
    }

    [Fact]
    public async Task A_finding_of_an_older_head_is_not_posted_and_says_why()
    {
        ReviewFindingsRun.Serve(_f.Server, "succeeded", head: "0123456789abcdef", findings: ReviewFindingsRun.Finding(File, 12, "issue", Why));
        var page = await Opened();
        var finding = Assert.Single(page.Findings.Above);

        await page.Findings.Post(finding, Token);

        Assert.False(finding.CanPost);
        Assert.Contains("older commit", finding.WhyNoPost, StringComparison.Ordinal);
        Assert.Empty(_f.Server.FindingSends);
    }

    [Fact]
    public async Task A_finding_with_only_a_named_place_is_never_posted_there()
    {
        var finding = ReviewFindingsRun.Finding(path: null, line: null, "issue", Why);
        (finding["namedPath"], finding["namedLine"]) = (File, 12);
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);
        var page = await Opened();

        await page.Findings.Post(Assert.Single(page.Findings.Above), Token);

        Assert.Contains("no line", page.Findings.Above[0].WhyNoPost, StringComparison.Ordinal);
        Assert.Empty(_f.Server.FindingSends);
    }

    [Fact]
    public async Task Dismiss_stays_after_a_reopen_and_undo_brings_it_back()
    {
        Serve();
        var page = await Opened();

        await page.Findings.Dismiss(Placed(page));
        var again = await Opened();
        var kept = Placed(again).IsDismissed;
        await again.Findings.Undo(Placed(again));
        var third = await Opened();

        Assert.True(kept);
        Assert.False(Placed(third).IsDismissed);
    }

    [Fact]
    public async Task A_posted_finding_still_says_so_after_a_reopen()
    {
        Serve();
        var page = await Opened();
        await page.Findings.Post(Placed(page), Token);

        var again = await Opened();

        Assert.True(Placed(again).IsPosted);
        Assert.False(Placed(again).CanPost);
    }

    [Theory]
    [InlineData("""{"already":false,"unsure":true}""", System.Net.HttpStatusCode.OK)]
    [InlineData("", System.Net.HttpStatusCode.ServiceUnavailable)]
    public async Task A_post_with_a_lost_answer_says_it_is_not_sure_and_can_be_pressed_again(string body, System.Net.HttpStatusCode status)
    {
        Serve();
        var page = await Opened();
        _f.Server.ReviewFindingAnswer = new RouteAnswer(status, body);

        await page.Findings.Post(Placed(page), Token);
        var (note, posted, again) = (Placed(page).PostNote, Placed(page).IsPosted, Placed(page).CanPost);
        _f.Server.ReviewFindingAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, """{"already":true}""");
        await page.Findings.Post(Placed(page), Token);

        Assert.Equal(("Not sure it was posted, look on GitHub.", false, true), (note, posted, again));
        Assert.True(Placed(page).IsPosted);
        Assert.Equal(2, _f.Server.FindingSends.Count);
    }

    [Fact]
    public async Task The_same_finding_in_a_later_review_at_its_place_shows_as_posted()
    {
        Serve();
        var page = await Opened();
        await page.Findings.Post(Placed(page), Token);
        ReviewFindingsRun.Serve(_f.Server, "succeeded", head: "0123456789abcdef", findings: ReviewFindingsRun.Finding(File, 12, "issue", Why));

        var later = await Opened();

        Assert.True(Assert.Single(later.Findings.Above).IsPosted);
    }

    [Fact]
    public async Task The_comment_that_differs_from_the_finding_is_on_screen_before_a_post()
    {
        var finding = ReviewFindingsRun.Finding(File, 12, "issue", Why);
        finding["comment"] = "This loses the second write.";
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);

        var page = await Opened();

        Assert.True(Placed(page).ShowsDraft);
        Assert.Equal("This loses the second write.", Placed(page).Draft);
    }

    [Fact]
    public async Task A_mention_of_the_prefilled_comment_is_quoted_and_a_typed_one_is_sent_as_typed()
    {
        var finding = ReviewFindingsRun.Finding(File, 12, "issue", Why);
        finding["comment"] = "Ask @octocat and `@kept`, see https://x.test/@path.";
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);
        var page = await Opened();
        var prefilled = Placed(page).Draft;

        Placed(page).Draft = "Ask @octocat.";
        await page.Findings.Post(Placed(page), Token);

        Assert.Equal("Ask `@octocat` and `@kept`, see https://x.test/@path.", prefilled);
        Assert.Equal("Ask @octocat.", Assert.Single(_f.Server.FindingSends).Text);
    }

    [Theory]
    [InlineData("@a/team", "`@a/team`")]
    [InlineData("a@b.com", "a@b.com")]
    [InlineData("a ` then @bob", "a ` then ``@bob``")]
    [InlineData("```\n@in\n```\n@out", "```\n@in\n```\n`@out`")]
    [InlineData("The ` key fails.\n\nAsk @octocat about the ` key.", "The ` key fails.\n\nAsk ``@octocat`` about the ` key.")]
    public void A_mention_outside_code_is_quoted(string text, string quoted) =>
        Assert.Equal(quoted, ReviewMentions.Quoted(text));

    [Fact]
    public void A_very_long_text_full_of_single_backticks_is_still_quoted()
    {
        var paragraphs = string.Concat(Enumerable.Repeat("` x\n\n", 20_000));

        Assert.Equal(paragraphs + "``@octocat``", ReviewMentions.Quoted(paragraphs + "@octocat"));
    }

    [Fact]
    public async Task A_posted_finding_cannot_be_dismissed()
    {
        Serve();
        var page = await Opened();
        await page.Findings.Post(Placed(page), Token);

        await page.Findings.Dismiss(Placed(page));

        Assert.False(Placed(page).CanDismiss);
        Assert.False(Placed(page).IsDismissed);
        Assert.True(Placed(await Opened()).IsPosted);
    }

    [Fact]
    public async Task A_second_pages_press_shows_that_it_was_there_already()
    {
        Serve();
        var (one, two) = (await Opened(), await Opened());
        var gate = _f.Server.ReviewFindingGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = one.Findings.Post(Placed(one), Token);
        _f.Server.ReviewFindingAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, """{"already":true}""");
        var second = two.Findings.Post(Placed(two), Token);
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.True(Placed(two).IsPosted);
        Assert.Equal(Labels.ReviewAlreadyPosted, Placed(two).PostNote);
    }

    [Fact]
    public async Task A_switch_of_pull_request_in_the_middle_of_a_post_keeps_the_mark_with_the_first_one()
    {
        Serve();
        var page = await Opened();
        var gate = _f.Server.ReviewFindingGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var post = page.Findings.Post(Placed(page), Token);
        page.Findings.Bind(new Uri(ReviewPageFixture.Url.ToString()), new ReviewFindingsTarget(ReviewPageFixture.Repo, 7, "https://github.com/acme/api/pull/7", ReviewFindingsRun.Head));
        await page.Findings.Work;
        gate.SetResult();
        await post;
        await _preferences.Flush();
        var stored = await _preferences.Load(Token);

        Assert.Equal([ReviewFindingsRun.Pull], stored.ReviewsFindings!.Keys, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("SND-API-005")]
    [InlineData("SND-API-002")]
    public async Task A_server_fault_is_not_sure(string code)
    {
        Serve();
        var page = await Opened();
        _f.Server.ReviewFindingAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.InternalServerError, code, "it failed");

        await page.Findings.Post(Placed(page), Token);

        Assert.Equal(Labels.ReviewUnsure, Placed(page).PostNote);
    }

    [Fact]
    public async Task The_words_stay_as_they_are_while_the_post_is_under_way()
    {
        Serve();
        var page = await Opened();
        var gate = _f.Server.ReviewFindingGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var post = page.Findings.Post(Placed(page), Token);
        var during = Placed(page).IsPosting;
        gate.SetResult();
        await post;

        Assert.True(during);
        Assert.False(Placed(page).IsPosting);
    }

    [Theory]
    [InlineData("""{"already":false}""", true)]
    [InlineData("""{"already":true}""", false)]
    public async Task After_a_reopen_a_posted_finding_shows_the_words_that_went_out_when_they_are_known(string answer, bool shown)
    {
        var finding = ReviewFindingsRun.Finding(File, 12, "issue", Why);
        finding["comment"] = "The reviewer's words.";
        ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: finding);
        _f.Server.ReviewFindingAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, answer);
        var page = await Opened();
        Placed(page).Draft = "Said by me.";
        await page.Findings.Post(Placed(page), Token);

        var again = await Opened();

        Assert.Equal(shown, Placed(again).ShowsDraft);
        Assert.Equal(shown ? "Said by me." : "The reviewer's words.", Placed(again).Draft);
    }

    [Fact]
    public async Task A_second_read_of_the_same_review_keeps_an_edited_comment()
    {
        Serve();
        var page = await Opened();
        Placed(page).Edit();
        Placed(page).Draft = "Half written.";

        page.Findings.Resume();
        await page.Findings.Work;

        Assert.Equal(("Half written.", true), (Placed(page).Draft, Placed(page).IsEditing));
    }

    private void Serve() => ReviewFindingsRun.Serve(_f.Server, "succeeded", findings: ReviewFindingsRun.Finding(File, 12, "issue", Why));

    private static ReviewFindingViewModel Placed(ReviewPageViewModel page) => Assert.Single(page.Diff.Rows.OfType<ReviewDiffFindingRow>()).Finding;

    // a page that keeps what the viewer did, as the app's does
    private async Task<ReviewPageViewModel> Opened()
    {
        _f.Serve("full");
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, _preferences, clock: _f.Clock) { IsWide = true };
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        await page.Findings.Work;
        return page;
    }
}
