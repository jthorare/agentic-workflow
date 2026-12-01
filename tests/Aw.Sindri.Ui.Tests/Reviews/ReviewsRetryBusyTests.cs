using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>Retry shows that it is working and that a failed try happened (#4851).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsRetryBusyTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Down() => _f.Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");

    [Fact]
    public async Task While_the_read_runs_Retry_is_busy_and_a_second_press_starts_no_second_read()
    {
        Down();
        var page = await _f.Shown(Token);
        var gate = new TaskCompletionSource();
        _f.Server.ReviewsGate = gate;

        var press = page.Retry(Token);
        var second = page.Retry(Token);

        Assert.Equal((true, "Retrying…", 2), (page.IsRetrying, page.RetryText, _f.Server.ReviewsCalls));   // the first read plus one retry
        gate.SetResult();
        await Task.WhenAll(press, second);
        Assert.Equal((false, "Retry"), (page.IsRetrying, page.RetryText));
    }

    [Fact]
    public async Task A_retry_that_fails_again_says_when_it_tried()
    {
        Down();
        var page = await _f.Shown(Token);

        await page.Retry(Token);

        Assert.Equal("Still no answer, tried at 00:00", page.RetryNote);
    }

    [Fact]
    public async Task A_retry_that_works_has_no_note()
    {
        Down();
        var page = await _f.Shown(Token);
        _f.Serve("some");

        await page.Retry(Token);

        Assert.Equal(string.Empty, page.RetryNote);
    }
}
