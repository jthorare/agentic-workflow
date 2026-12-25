using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.RerunReviewChecks;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.RerunReviewChecks;

/// <summary>Running failed checks again (issue 3099): one run for two presses, none for a moved PR, and only for the person.</summary>
[Lane(TestLane.Unit)]
public sealed class RerunReviewChecksServiceTests : IDisposable
{
    private static readonly string _head = new('a', 40);
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { RerunCount = 1 };
    private readonly RerunGate _gate;
    private readonly RerunReviewChecksService _service;

    public RerunReviewChecksServiceTests()
    {
        _gate = new RerunGate(_h.Clock);
        _ = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        var record = new ReviewPull("acme/api", 1, "Add retry budget", "sam-dev", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([record], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        _service = new RerunReviewChecksService(_h.Callers, new FakeReviewRepos(), facts, _forge, _gate);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    private async Task<Result<RerunReviewChecksResponse>> Press(string? head = null, CallerClass caller = CallerClass.Human)
    {
        using var entered = _h.Callers.Enter(new CallerContext(caller, Terminal: false, "test", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null));
        return await _service.Handle(new RerunReviewChecksRequest("acme", "api", 1, head ?? _head), Token);
    }

    [Fact]
    public async Task Two_presses_are_one_run()
    {
        var first = await Press();
        var second = await Press();

        Assert.Equal(("rerun", "recent"), (first.Value.Outcome, second.Value.Outcome));
        _ = Assert.Single(_forge.Reruns);
    }

    [Fact]
    public async Task A_press_after_a_minute_asks_again()
    {
        _ = await Press();
        _h.Clock.Advance(TimeSpan.FromSeconds(61));

        var second = await Press();

        Assert.Equal("rerun", second.Value.Outcome);
        Assert.Equal(2, _forge.Reruns.Count);
    }

    [Theory]
    [InlineData(3, 0, false, "nothing")]
    [InlineData(3, 0, true, "running")]
    public async Task A_press_GitHub_took_nothing_of_is_asked_again(int asked, int accepted, bool stillRunning, string outcome)
    {
        _forge.RerunAnswer = new PullRerun(asked, accepted, "made-up refusal", stillRunning);

        var first = await Press();
        var second = await Press();

        Assert.Equal((outcome, outcome), (first.Value.Outcome, second.Value.Outcome));
        Assert.Equal(2, _forge.Reruns.Count);
    }

    [Theory]
    [InlineData(false, "partial")]
    [InlineData(true, "partial-running")]
    public async Task A_run_GitHub_took_part_of_says_how_much_and_why(bool stillRunning, string outcome)
    {
        _forge.RerunAnswer = new PullRerun(3, 1, "made-up refusal", stillRunning);

        var answer = await Press();

        Assert.Equal((outcome, 3, 1, "made-up refusal"), (answer.Value.Outcome, answer.Value.Asked, answer.Value.Accepted, answer.Value.Reason));
    }

    [Fact]
    public async Task A_new_commit_since_the_page_was_read_runs_nothing()
    {
        var answer = await Press(new string('b', 40));

        Assert.Equal("moved", answer.Value.Outcome);
        Assert.Empty(_forge.Reruns);
    }

    [Fact]
    public async Task An_agent_session_is_refused()
    {
        var answer = await Press(caller: CallerClass.Session);

        Assert.True(answer.IsError);
        Assert.Empty(_forge.Reruns);
    }
}
