using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// RetryRead lifecycle on the Linear issue sheet (#5305): early-return guards, in-flight Loading and busy state without duplicate reads, live API URL after a restart, and keyboard focus requests.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearIssueSheetRetryTests
{
    private readonly LinearIssueSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task RetryRead_does_nothing_before_Open()
    {
        _f.Server.LinearIssueGate = Gate();

        var retry = _f.Sheet.RetryRead(Token);

        Assert.True(retry.IsCompleted);
        await retry;
        Assert.Empty(_f.Server.LinearIssueUrls);
        Assert.Equal((FramePhase.Empty, string.Empty, false), (_f.Sheet.Phase, _f.Sheet.ProblemText, _f.Sheet.CanOpenInLinear));
    }

    [Fact]
    public async Task RetryRead_does_nothing_when_Retry_is_not_offered()
    {
        _f.Server.LinearIssueAnswer = LinearIssueSheetFixture.NotFound("https://linear.app/acme/issue/ENG-99");
        var notSynced = await _f.Opened("ENG-99", Token);
        _f.Server.LinearIssueGate = Gate();
        var calls = _f.Server.LinearIssueUrls.Count;

        var first = notSynced.RetryRead(Token);
        Assert.True(first.IsCompleted);
        await first;
        Assert.Equal((calls, FramePhase.NotFound, "ENG-99 isn't synced yet", true), (_f.Server.LinearIssueUrls.Count, notSynced.Phase, notSynced.ProblemText, notSynced.CanOpenInLinear));

        _f.Server.LinearIssueGate = null;
        _f.Server.LinearIssueAnswer = new RouteAnswer(HttpStatusCode.NotFound, string.Empty);
        var older = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueGate = Gate();
        calls = _f.Server.LinearIssueUrls.Count;

        var second = older.RetryRead(Token);
        Assert.True(second.IsCompleted);
        await second;
        Assert.Equal((calls, FramePhase.Refused, Labels.LinearSindriOlder, false), (_f.Server.LinearIssueUrls.Count, older.Phase, older.ProblemText, older.CanOpenInLinear));

        _f.Server.LinearIssueGate = null;
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        var shown = await _f.Opened("ENG-13", Token);
        _f.Server.LinearIssueGate = Gate();
        calls = _f.Server.LinearIssueUrls.Count;

        var third = shown.RetryRead(Token);
        Assert.True(third.IsCompleted);
        await third;
        Assert.Equal((calls, FramePhase.Shown, string.Empty, false), (_f.Server.LinearIssueUrls.Count, shown.Phase, shown.ProblemText, shown.CanOpenInLinear));
    }

    [Fact]
    public async Task RetryRead_from_a_problem_resets_to_Loading_and_blocks_duplicate_reads_while_in_flight()
    {
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        var sheet = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        var gate = _f.Server.LinearIssueGate = Gate();

        var first = sheet.RetryRead(Token);

        Assert.False(first.IsCompleted);
        Assert.Equal((FramePhase.Loading, false, true, 2), (sheet.Phase, sheet.CanRetryRead, sheet.IsRetryingRead, _f.Server.LinearIssueUrls.Count));

        var duplicate = sheet.RetryRead(Token);
        Assert.True(duplicate.IsCompleted);
        await duplicate;
        Assert.Equal(2, _f.Server.LinearIssueUrls.Count);

        gate.SetResult();
        await first;

        Assert.Equal((FramePhase.Shown, false, false), (sheet.Phase, sheet.CanRetryRead, sheet.IsRetryingRead));
    }

    [Fact]
    public async Task RetryRead_on_a_failed_refresh_marks_busy_and_blocks_duplicate_reads_until_the_read_ends()
    {
        var sheet = await _f.Opened("ENG-12", Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        await sheet.Refresh(LinearIssueSheetFixture.Url, Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        var gate = _f.Server.LinearIssueGate = Gate();

        var first = sheet.RetryRead(Token);

        Assert.False(first.IsCompleted);
        Assert.Equal((FramePhase.Shown, true, 3), (sheet.Phase, sheet.IsRetryingRead, _f.Server.LinearIssueUrls.Count));

        var duplicate = sheet.RetryRead(Token);
        Assert.True(duplicate.IsCompleted);
        await duplicate;
        Assert.Equal(3, _f.Server.LinearIssueUrls.Count);

        gate.SetResult();
        await first;

        Assert.Equal((FramePhase.Shown, string.Empty, false, false), (sheet.Phase, sheet.Note, sheet.CanRetryNote, sheet.IsRetryingRead));
    }

    [Fact]
    public async Task RetryRead_uses_the_live_api_url_when_Sindri_restarts_on_a_new_port()
    {
        var live = new Uri("http://127.0.0.1:7410/");
        var restarted = new Uri("http://127.0.0.1:7493/");
        var sheet = new LinearIssueSheetViewModel(_f.Server, _f.Launcher, _f.Clock, () => live);
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        await sheet.Open(live, "ENG-12", Token);

        live = restarted;
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        await sheet.RetryRead(Token);

        Assert.Equal((FramePhase.Shown, restarted), (sheet.Phase, _f.Server.LinearIssueUrls[^1]));
    }

    [Fact]
    public async Task RetryRead_requests_focus_on_Retry_when_it_fails_again_and_on_the_sheet_when_it_succeeds()
    {
        var focus = new List<LinearIssueFocus>();
        _f.Sheet.FocusRequested += (_, e) => focus.Add(e.Value);
        _f.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        var sheet = await _f.Opened("ENG-12", Token);
        Assert.Empty(focus);

        await sheet.RetryRead(Token);
        _f.Server.LinearIssueAnswer = RouteAnswer.Api("linear-issue", "full");
        await sheet.RetryRead(Token);

        Assert.Equal([LinearIssueFocus.ReadRetry, LinearIssueFocus.Sheet], focus);
    }
}
