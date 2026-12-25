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
    private readonly RerunGate _gate = new(TimeProvider.System);
    private readonly RerunReviewChecksService _service;

    public RerunReviewChecksServiceTests()
    {
        _ = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        var record = new ReviewPull("acme/api", 1, "Add retry budget", "sam-dev", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([record], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        _service = new RerunReviewChecksService(_h.Callers, new Repos(), facts, _forge, _gate);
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

        Assert.Equal(("rerun", "rerun"), (first.Value.Outcome, second.Value.Outcome));
        _ = Assert.Single(_forge.Reruns);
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

    private sealed class Repos : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}
