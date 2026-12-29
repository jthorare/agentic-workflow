using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>"Run failed checks again" (issue 2980): a press sends it, and its state stays until the new run shows.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewRerunTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_head_with_no_failed_check_shows_no_row()
    {
        var page = await Opened("success");

        Assert.False(page.ShowsRerun);
        Assert.Empty(_f.Server.RerunSends);
    }

    [Fact]
    public async Task Opening_a_page_with_failed_checks_offers_the_button_and_sends_nothing()
    {
        var page = await Opened("failure", "failure", "success");

        Assert.Equal(("2 checks failed", true), (page.RerunSummary, page.CanRerun));
        Assert.Empty(_f.Server.RerunSends);
    }

    [Fact]
    public async Task A_press_names_the_head_and_waits_until_the_new_run_shows()
    {
        var page = await Opened("failure");
        _f.Server.ReviewRerunAnswer = Sent("""{"rerun":1}""");

        var press = page.RerunFailedChecks(Token);
        Assert.False(page.CanRerun);
        Assert.Contains("Waiting for the new run", page.RerunNote, StringComparison.Ordinal);
        Serve("in_progress");
        await Elapse(press);

        Assert.Equal(new ReviewRerunSend(Head()), Assert.Single(_f.Server.RerunSends));
        Assert.False(page.ShowsRerun);
    }

    [Fact]
    public async Task A_new_run_that_never_shows_ends_the_wait_and_says_so()
    {
        var page = await Opened("failure");

        await Elapse(page.RerunFailedChecks(Token));

        Assert.Equal((Labels.ReviewRerunNotSeen, true), (page.RerunNote, page.CanRerun));
    }

    [Theory]
    [InlineData("""{"rerun":0}""", Labels.ReviewRerunNone)]
    [InlineData("""{"rerun":0,"unsure":true}""", Labels.ReviewRerunUnsure)]
    public async Task An_answer_that_started_nothing_says_so_and_can_be_pressed_again(string answer, string told)
    {
        var page = await Opened("failure");
        _f.Server.ReviewRerunAnswer = Sent(answer);

        await page.RerunFailedChecks(Token);

        Assert.Equal((told, true), (page.RerunNote, page.CanRerun));
    }

    [Fact]
    public async Task A_check_GitHub_left_out_is_named_and_stays_after_the_new_run_shows()
    {
        var page = await Opened("failure", "failure");
        _f.Server.ReviewRerunAnswer = Sent("""{"rerun":1,"refused":[{"name":"scan","why":"Not rerequestable"}]}""");

        var press = page.RerunFailedChecks(Token);
        Serve("in_progress", "failure");
        await Elapse(press);

        Assert.Equal("Not run again: scan (Not rerequestable).", page.RerunNote);
    }

    [Fact]
    public async Task A_refusal_shows_its_sentence()
    {
        var page = await Opened("failure");
        _f.Server.ReviewRerunAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-REVIEW-011", "GitHub refused to run the checks again. Not allowed");

        await page.RerunFailedChecks(Token);

        Assert.Contains("GitHub refused to run the checks again. Not allowed", page.RerunNote, StringComparison.Ordinal);
        Assert.True(page.CanRerun);
    }

    private static RouteAnswer Sent(string json) => new(HttpStatusCode.OK, json);

    private static string Head() => ReviewPageFixture.Golden("full")["pr"]!["head"]!["sha"]!.GetValue<string>();

    private async Task<ReviewPageViewModel> Opened(params string[] conclusions)
    {
        Serve(conclusions);
        return await _f.Opened(Token);
    }

    // The full golden whose CI runs end as named; "in_progress" is a run that has not ended.
    private void Serve(params string[] conclusions)
    {
        var json = ReviewPageFixture.Golden("full");
        var ci = json["panels"]!.AsArray().Single(p => string.Equals(p!["id"]!.GetValue<string>(), "ci", StringComparison.Ordinal))!;
        var runs = conclusions.Select((c, i) =>
        {
            var running = string.Equals(c, "in_progress", StringComparison.Ordinal);
            return (JsonNode)new JsonObject { ["name"] = "job" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), ["app"] = "github-actions", ["status"] = running ? c : "completed", ["conclusion"] = running ? null : c, ["sha7"] = "abc1234", ["url"] = "https://github.com/acme/api" };
        });
        ci["data"] = new JsonObject { ["runs"] = new JsonArray([.. runs]) };
        _f.Serve(json);
    }

    // The clock moves until the press has ended: each look waits its own seconds.
    private async Task Elapse(Task press)
    {
        while (!press.IsCompleted)
        {
            _f.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Yield();
        }

        await press;
    }
}
