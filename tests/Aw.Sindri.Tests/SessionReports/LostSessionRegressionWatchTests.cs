using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The watch's last read after a session is lost: the launch's marker files are gone by then. A real result file in a temp directory, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class LostSessionRegressionWatchTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("aw-lost-watch-").FullName;
    private readonly SessionHarness _s = new();
    private readonly FakeAgentSessions _sessions = new();
    private int _polls;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task A_result_older_than_a_prompt_after_a_handled_turn_is_not_accepted_once_the_markers_are_deleted()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        await Result("""{"skill":"review","waiting":"which base branch?"}""");
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now - SkillStepWatching.Settle - TimeSpan.FromSeconds(1));

        var ended = await LostAfterPrompt(SkillFixtures.Review, "review");

        Assert.Null(ended.Outcome);
        Assert.Equal("The result predates the latest prompt", ended.LostDetail);
    }

    [Fact]
    public async Task A_complete_result_followed_by_a_prompt_before_any_handled_turn_still_counts()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        await Result("""{"skill":"bugFixOrchestrator","status":"partial","branch":"fix/x"}""");
        _s.Files.EndTurn(A.FirstLaunchId, _s.Now);   // inside the settle window

        var ended = await LostAfterPrompt(SkillFixtures.BugFixOrchestrator, "bugFixOrchestrator");

        Assert.Equal("partial", ended.Outcome);
    }

    [Fact]
    public async Task A_turn_after_a_terminal_answer_that_leaves_the_result_file_closes_the_question()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        await Result("""{"skill":"review","waiting":"which base branch?"}""");
        var launch = A.FirstLaunchId;
        _s.Files.EndTurn(launch, _s.Now - SkillStepWatching.Settle - TimeSpan.FromSeconds(10));
        var questions = new AskedAndClosed();
        var watching = Watching(questions);
        var watch = new SkillWatch(launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10))
        {
            Asks = new SkillQuestionTarget(WorkflowRunId.From("pr-review@1:1"), NodeId.From("skill"), Item: null),
        };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, limit.Token);

        var watched = watching.Watch(watch, static () => { }, stop.Token);
        await questions.Asked.Task.WaitAsync(stop.Token);
        _s.Files.Prompt(launch, _s.Now - SkillStepWatching.Settle - TimeSpan.FromSeconds(5));
        _s.Files.EndTurn(launch, _s.Now - SkillStepWatching.Settle - TimeSpan.FromSeconds(1));
        await questions.Closed.Task.WaitAsync(stop.Token);

        _sessions.End(launch, SessionEndReason.Lost, exitCode: null);
        _ = await watched;
    }

    private SkillNodeWatching Watching(IQuestionPort? questions = null) =>
        new(_sessions, _s.Files, new AgentLaunchRecorder(_s.Views.Slice.Store, _s.Views.Slice.Held, _s.Views.Slice.Events, _s.Liveness, _s.Views.Slice.Clock),
            new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), _s.Views.Slice.Clock, questions: questions);

    private sealed class AskedAndClosed : IQuestionPort
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<Kernel.Result<Kernel.Unit>> Post(QuestionAsk ask, CancellationToken cancellationToken)
        {
            _ = Asked.TrySetResult();
            return new(Kernel.Unit.Value);
        }

        public ValueTask<Kernel.Result<Kernel.Unit>> Close(WorkflowRunId run, NodeId node, int? item, LaunchId launch, CancellationToken cancellationToken)
        {
            _ = Closed.TrySetResult();
            return new(Kernel.Unit.Value);
        }
    }

    private async Task Result(string json)
    {
        var path = SkillLaunchEnv.ResultFileOf(_directory, A.FirstLaunchId);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(json), TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, _s.Now.AddMinutes(-5).UtcDateTime);
    }

    // Watches the session through a prompt newer than the result, then loses it: 'session.ended' deletes the markers first.
    private async Task<SkillNodeEnded> LostAfterPrompt(SkillBlockManifest block, string skill)
    {
        var launch = A.FirstLaunchId;
        var watching = Watching();
        var watch = new SkillWatch(launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), skill, block, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, limit.Token);

        _s.Files.Prompt(launch, _s.Now.AddMinutes(-1));
        var watched = watching.Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        while (Volatile.Read(ref _polls) < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, stop.Token);
        }

        _s.Files.Forget(launch);
        _sessions.End(launch, SessionEndReason.Lost, exitCode: null);
        return await watched;
    }
}
