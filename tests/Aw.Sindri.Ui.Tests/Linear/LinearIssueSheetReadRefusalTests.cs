using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// A refused read of a Linear issue names the real refusal and its code with Retry, and says "Sindri isn't answering" only when nothing answered (#5305).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearIssueSheetReadRefusalTests
{
    private readonly LinearIssueSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stalled_view_names_the_refusal_and_offers_Retry()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Views stalled at event 100 · SND-VIEW-001", false, true, "Retry"),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead, sheet.RetryText));
    }

    [Fact]
    public async Task A_Context_refusal_names_the_refusal_and_offers_Retry()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-CONTEXT-002", "context store is not ready");

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Context store is not ready · SND-CONTEXT-002", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task An_unreadable_body_names_the_code_and_offers_Retry()
    {
        _f.Server.LinearIssueAnswer = new RouteAnswer(HttpStatusCode.OK, "not json");

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Unreadable, "/sindri/linear/issues/ENG-12 answered with something this build can't read · SND-UI-003", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task Nothing_answering_says_Sindri_isnt_answering_and_offers_Retry()
    {
        _f.Server.GoDown();

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Sindri isn't answering", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task Not_running_says_Sindri_isnt_answering_and_offers_Retry()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-001", "Sindri is not running");

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Sindri isn't answering", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task A_403_refusal_names_its_code_and_offers_Retry()
    {
        _f.Server.Refusal = ("SND-AUTH-001", "human token missing or stale");

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Human token missing or stale · SND-AUTH-001", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task A_deadline_timeout_says_Sindri_isnt_answering_and_offers_Retry()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-002", SindriUiErrors.DeadlineMessage("127.0.0.1:7410", 120));

        var sheet = await _f.Opened("ENG-12", Token);

        Assert.Equal(
            (FramePhase.Refused, "Sindri isn't answering", false, true),
            (sheet.Phase, sheet.ProblemText, sheet.CanOpenInLinear, sheet.CanRetryRead));
    }

    [Fact]
    public async Task An_older_Sindri_and_a_not_synced_issue_offer_no_Retry()
    {
        _f.Server.LinearIssueAnswer = new RouteAnswer(HttpStatusCode.NotFound, string.Empty);
        var older = await _f.Opened("ENG-12", Token);
        var olderState = (older.CanRetryRead, older.CanOpenInLinear);

        _f.Server.LinearIssueAnswer = LinearIssueSheetFixture.NotFound("https://linear.app/acme/issue/ENG-99");
        var notSynced = await _f.Opened("ENG-99", Token);

        Assert.Equal((false, false), olderState);
        Assert.Equal((false, true), (notSynced.CanRetryRead, notSynced.CanOpenInLinear));
    }

    [Fact]
    public async Task Retry_reads_the_issue_again_and_draws_it_when_the_next_read_succeeds()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        var sheet = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");

        await sheet.RetryRead(Token);

        Assert.Equal(
            (FramePhase.Shown, "Retry budget for the sync worker", string.Empty, false),
            (sheet.Phase, sheet.Title, sheet.ProblemText, sheet.CanRetryRead));
    }

    [Fact]
    public async Task A_refused_refresh_keeps_the_issue_names_the_refusal_and_Retry_clears_the_note()
    {
        var sheet = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");

        await sheet.Refresh(LinearIssueSheetFixture.Url, Token);

        Assert.Equal(
            (FramePhase.Shown, "Retry budget for the sync worker", "Views stalled at event 100 · SND-VIEW-001", true),
            (sheet.Phase, sheet.Title, sheet.Note, sheet.CanRetryNote));

        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        await sheet.RetryRead(Token);

        Assert.Equal((FramePhase.Shown, string.Empty, false), (sheet.Phase, sheet.Note, sheet.CanRetryNote));
    }

    [Fact]
    public async Task A_refused_refresh_with_unsaved_edits_clears_its_note_when_Retry_succeeds()
    {
        var edit = new LinearIssueEditFixture();
        var sheet = await edit.Opened(Token);
        edit.Pick("Priority", "High");
        edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-CONTEXT-002", "context store is not ready");

        await sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Assert.Equal(("Context store is not ready · SND-CONTEXT-002", true), (sheet.Note, sheet.CanRetryNote));

        edit.Serve(LinearIssueEditFixture.Issue("writable"));
        await sheet.RetryRead(Token);

        Assert.Equal((string.Empty, false, "High", true), (sheet.Note, sheet.CanRetryNote, edit.Field("Priority").Selected?.Name, sheet.HasChanges));
    }

    [Fact]
    public async Task A_bare_404_refresh_keeps_the_issue_says_older_and_offers_no_Retry()
    {
        var sheet = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueAnswer = new RouteAnswer(HttpStatusCode.NotFound, string.Empty);

        await sheet.Refresh(LinearIssueSheetFixture.Url, Token);

        Assert.Equal((FramePhase.Shown, Labels.LinearSindriOlder, false), (sheet.Phase, sheet.Note, sheet.CanRetryNote));
    }

    [Fact]
    public async Task A_not_synced_refresh_with_unsaved_edits_clears_a_prior_note_and_Retry()
    {
        var edit = new LinearIssueEditFixture();
        var sheet = await edit.Opened(Token);
        edit.Pick("Priority", "High");
        edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        await sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Assert.Equal(("Views stalled at event 100 · SND-VIEW-001", true), (sheet.Note, sheet.CanRetryNote));

        edit.Server.LinearIssueAnswer = LinearIssueSheetFixture.NotFound();
        await sheet.Refresh(LinearIssueEditFixture.Url, Token);

        Assert.Equal((FramePhase.Shown, string.Empty, false, true), (sheet.Phase, sheet.Note, sheet.CanRetryNote, sheet.HasChanges));
    }

    [Theory]
    [InlineData("SND-UI-001", true)]
    [InlineData("SND-UI-002", true)]
    [InlineData("SND-UI-003", false)]
    [InlineData("SND-VIEW-001", false)]
    [InlineData("SND-CONTEXT-002", false)]
    public void Only_the_two_codes_of_a_Sindri_that_did_not_answer_count_as_not_answering(string code, bool expected)
    {
        var error = new Error(code, ErrorKind.Unavailable, "a failure");

        Assert.Equal(expected, SindriApiReads.IsNotAnswering(error));
    }
}
