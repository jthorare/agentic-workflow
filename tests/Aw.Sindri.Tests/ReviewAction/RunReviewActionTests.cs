using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.ReviewAction;

/// <summary>Running a custom review action (#5525 R3): only the human runs it, the script gets the PR's quoted values, and a failing script is an answer.</summary>
[Lane(TestLane.Unit)]
public sealed class RunReviewActionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RunReviewActionRequest Request(string command = "echo {head} {number}", string head = "feat/retry", string url = "https://github.com/acme/api/pull/7") =>
        new("acme", "api", 7, command, url, head, "main");

    private static string? Code(RunReviewActionRequest request)
    {
        var result = new RunReviewActionValidator().Validate(request);
        return result.IsError ? result.Error.Code : null;
    }

    private sealed class Runner(ReviewActionRun answer) : IReviewActionRunner
    {
        public string? Script { get; private set; }

        public ValueTask<ReviewActionRun> Run(string script, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Script = script;
            return ValueTask.FromResult(answer);
        }
    }

    private static async Task<(Aw.Kernel.Result<RunReviewActionResponse> Result, Runner Runner)> Run(CallerContext caller, ReviewActionRun answer, RunReviewActionRequest? request = null)
    {
        var h = new SliceHarness();
        var runner = new Runner(answer);
        using var entered = h.Callers.Enter(caller);
        return (await new RunReviewActionService(h.Callers, runner).Handle(request ?? Request(), Token), runner);
    }

    private static CallerContext Caller(Func<CallerContextBuilder, CallerContextBuilder> shape) => shape(new CallerContextBuilder()).Build();

    [Fact]
    public async Task The_human_runs_the_script_with_the_pr_values_quoted()
    {
        var (result, runner) = await Run(Caller(static b => b.Human()), new ReviewActionRun(ReviewActionEnd.Exited, 0, "done\n"), Request(head: "x'; touch /tmp/pwned; '"));

        Assert.True(result.IsSuccess);
        Assert.Equal("echo 'x'\\''; touch /tmp/pwned; '\\''' '7'", runner.Script);
        Assert.Equal(new RunReviewActionResponse(Ran: true, 0, TimedOut: false, "done\n"), result.Value);
    }

    [Fact]
    public async Task A_session_is_refused_and_nothing_runs()
    {
        var (result, runner) = await Run(Caller(static b => b.Session()), new ReviewActionRun(ReviewActionEnd.Exited, 0, string.Empty));

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Null(runner.Script);
    }

    [Fact]
    public async Task A_non_zero_exit_and_a_timeout_are_answers()
    {
        var (failed, _) = await Run(Caller(static b => b.Human()), new ReviewActionRun(ReviewActionEnd.Exited, 3, "boom"));
        var (slow, _) = await Run(Caller(static b => b.Human()), new ReviewActionRun(ReviewActionEnd.TimedOut, -1, string.Empty));

        Assert.Equal(new RunReviewActionResponse(Ran: true, 3, TimedOut: false, "boom"), failed.Value);
        Assert.Equal(new RunReviewActionResponse(Ran: false, -1, TimedOut: true, string.Empty), slow.Value);
    }

    [Fact]
    public async Task Output_is_cut_to_its_last_4000_characters()
    {
        var (result, _) = await Run(Caller(static b => b.Human()), new ReviewActionRun(ReviewActionEnd.Exited, 0, new string('a', 3000) + new string('b', 4000)));

        Assert.Equal(new string('b', 4000), result.Value.Output);
    }

    [Fact]
    public void A_good_request_passes() => Assert.Null(Code(Request()));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_command_is_refused(string command) => Assert.NotNull(Code(Request(command)));

    [Fact]
    public void A_command_of_2001_characters_a_control_character_in_a_branch_and_a_file_url_are_refused()
    {
        Assert.Null(Code(Request(new string('x', 2000))));
        Assert.NotNull(Code(Request(new string('x', 2001))));
        Assert.NotNull(Code(Request(head: "a\nb")));
        Assert.NotNull(Code(Request(url: "file:///etc/passwd")));
        Assert.NotNull(Code(new RunReviewActionRequest("ac me", "api", 7, "ls", "https://x.test/p", "a", "b")));
    }
}
