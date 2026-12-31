using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>
/// The 'run_skill' watch over a session that asked its owner a question (#5028): a later turn end with the same question file (a background subagent's notification, or the owner's prompt answered without rewriting the file)
/// leaves the owner-waiting marker set, so the idle sweep still leaves the session alone. A real result file in a temp directory, so the integration lane.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RunSkillWatchKeepsOwnerWaitingTests : IDisposable
{
    // why: the watch of a live session returns only on a result or an end; a wait that never comes true fails the test here instead of hanging the run
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

    private readonly string _directory = Directory.CreateTempSubdirectory("aw-skill-node-watching-").FullName;
    private readonly SessionHarness _s = new();
    private readonly FakeAgentSessions _sessions = new();
    private readonly FakeHostedSessions _hosted = new();
    private readonly FakeSessionNudges _nudges = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private int _polls;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LaunchId Launch => A.FirstLaunchId;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private IdleSessions Sweeper() => new(_s.Liveness, _s.Events(), _s.Views.Slice.Clock, _hosted, _nudges, new IdleReads(_s.Files, _snapshot), new StepTakeovers(new LaunchViews(_s.Views.Views), new NoInstances(), _s.Files));

    private SkillNodeWatching Watching(IQuestionPort? questions = null, IAgentSessions? sessions = null) =>
        new(sessions ?? _sessions, _s.Files, new AgentLaunchRecorder(_s.Views.Slice.Store, _s.Views.Slice.Held, _s.Views.Slice.Events, _s.Liveness, _s.Views.Slice.Clock), new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), _s.Views.Slice.Clock, questions: questions);

    private void Question()
    {
        var path = SkillLaunchEnv.ResultFileOf(_directory, Launch);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("""{"skill":"review","waiting":"which base branch?"}"""));
        File.SetLastWriteTimeUtc(path, _s.Now.AddMinutes(-5).UtcDateTime);
    }

    // Waits until the watch has run two more polls: the first may have started before the caller's change, the second saw it whole.
    private async Task TwoMorePolls(CancellationToken cancellationToken)
    {
        var seen = Volatile.Read(ref _polls);
        while (Volatile.Read(ref _polls) < seen + 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, cancellationToken);
        }
    }

    private int OwnerWaitingRows() => _s.Views.Slice.Store.Events.Count(static e => e.Envelope.Type == EventTypes.LaunchOwnerWaiting);

    [Fact]
    public async Task A_second_turn_end_over_the_same_question_file_keeps_the_marker_and_the_idle_sweep_leaves_the_session_alone()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;

        _s.Files.EndTurn(Launch, settled.AddSeconds(-2));   // the turn that asked
        var watched = Watching().Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);
        Assert.True(_s.Files.OwnerWaiting(Launch), "the turn that asked sets the marker");
        Assert.Equal(1, OwnerWaitingRows());

        _s.Files.EndTurn(Launch, settled.AddSeconds(-1));   // a second turn ends, the question file as it was
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.True(_s.Files.OwnerWaiting(Launch), "a second turn end over the same question file keeps the owner-waiting marker");
        Assert.Equal(1, OwnerWaitingRows());
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(600));
        _s.Liveness.Beat(Launch, _s.Now);
        Assert.Equal(0, await Sweeper().Sweep(Token));
    }

    [Fact]
    public async Task A_turn_the_owner_prompted_that_ends_without_rewriting_the_question_file_is_a_wait_with_no_question_the_idle_sweep_leaves_alone()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;

        _s.Files.EndTurn(Launch, settled.AddSeconds(-3));   // the turn that asked
        var watched = Watching().Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);
        Assert.True(_s.Files.OwnerWaiting(Launch), "the turn that asked sets the marker");
        Assert.Equal(1, OwnerWaitingRows());

        // the owner types a clarifying line (the prompt hook clears the turn files and touches the prompt file); the agent answers without rewriting the question file
        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, settled.AddSeconds(-2));
        _s.Files.EndTurn(Launch, settled.AddSeconds(-1));
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.True(_s.Files.OwnerWaiting(Launch), "a prompted turn that ends over the old question file keeps the owner-waiting marker");
        Assert.Equal(2, OwnerWaitingRows());
        var last = _s.Views.Slice.Events.Payload<LaunchOwnerWaiting>(_s.Views.Slice.Store.Events.Last(static e => e.Envelope.Type == EventTypes.LaunchOwnerWaiting)).Value;
        Assert.Equal(("noResult", null), (last.Reason, last.Text));   // why: the agent sits at its prompt for a new reason; the answered question is not asked again (GH-5917)
        _s.Views.Slice.Clock.Advance(TimeSpan.FromSeconds(600));
        _s.Liveness.Beat(Launch, _s.Now);
        Assert.Equal(0, await Sweeper().Sweep(Token));
    }

    [Fact]
    public async Task An_answer_typed_in_the_terminal_names_the_result_file_and_the_rewrite_finishes_the_step()   // issue 5956
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var result = SkillLaunchEnv.ResultFileOf(_directory, Launch);
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;
        _s.Files.EndTurn(Launch, settled.AddSeconds(-3));   // the turn that asked
        var port = new ClosingQuestionPort();
        var asking = watch with { Asks = new SkillQuestionTarget(WorkflowRunId.From("pr-review@1:1"), NodeId.From("skill"), Item: null) };
        var watched = Watching(port).Watch(asking, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);
        Assert.Equal((1, 0), (port.Posted, port.Closed));

        // the owner types in the terminal: the prompt hook is all the agent hears beside the typed words
        var heard = await HookShell.Run(TurnHookCommands.Prompt(markers: true), _directory, Launch, result, """{"prompt":"yes, main"}""", stop.Token);
        Assert.Contains("overwrite " + result, heard, StringComparison.Ordinal);
        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, settled.AddSeconds(-2));
        await TwoMorePolls(stop.Token);
        Assert.Equal(1, port.Closed);   // the card and the run stop waiting while the agent is still working
        var review = Path.Combine(_directory, "review.md");
        await File.WriteAllTextAsync(review, "fine", stop.Token);
        await File.WriteAllTextAsync(result, $$"""{"skill":"review","verdict":"PASS","review_file":"{{review}}"}""", stop.Token);
        File.SetLastWriteTimeUtc(result, settled.AddSeconds(-1.5).UtcDateTime);
        _s.Files.EndTurn(Launch, settled.AddSeconds(-1));

        var ended = await watched;

        Assert.Equal(("pass", false), (ended.Outcome, _s.Files.OwnerWaiting(Launch)));
    }

    [Fact]
    public async Task A_skill_turn_that_ends_with_background_work_and_no_result_is_not_a_wait_on_the_owner()   // issue 6198
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        _s.Files.SetBackgroundRunning(Launch, running: true);
        _s.Files.EndTurn(Launch, _s.Now - SkillStepWatching.Settle - TimeSpan.FromSeconds(1));
        var watched = Watching().Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.Equal(0, OwnerWaitingRows());
    }

    [Fact]
    public async Task A_question_the_owner_answered_stops_waiting_even_when_that_turn_leaves_background_work()   // issue 6198
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;
        _s.Files.EndTurn(Launch, settled.AddSeconds(-3));   // the turn that asked
        var watched = Watching().Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);

        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, settled.AddSeconds(-2));
        _s.Files.SetBackgroundRunning(Launch, running: true);
        _s.Files.EndTurn(Launch, settled.AddSeconds(-1));
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.False(_s.Files.OwnerWaiting(Launch));
        Assert.Equal(1, OwnerWaitingRows());
    }

    // why: a poll reads the prompt and the turn's end one after the other, and the owner's whole turn can fall between the two (issue 6601)
    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 2)]
    public async Task A_turn_that_ends_between_the_watchs_two_reads_is_read_with_the_owners_prompt(bool backgroundWork, bool waits, int rows)
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;
        _s.Files.EndTurn(Launch, settled.AddSeconds(-3));   // the turn that asked
        var sessions = new BetweenTheReads(_sessions);
        var watched = Watching(sessions: sessions).Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);

        sessions.Once(() =>
        {
            _s.Files.StartTurn(Launch);
            _s.Files.Prompt(Launch, settled.AddSeconds(-2));
            _s.Files.SetBackgroundRunning(Launch, backgroundWork);
            _s.Files.EndTurn(Launch, settled.AddSeconds(-1));
        });
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.Equal((waits, rows), (_s.Files.OwnerWaiting(Launch), OwnerWaitingRows()));
    }

    // why: the other way round, the prompt that falls between the two reads starts the next turn and answers nothing about the turn that was read
    [Fact]
    public async Task A_prompt_after_a_turns_end_does_not_answer_the_question_for_that_turn()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        _s.Liveness.Beat(Launch, _s.Now);
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10))
        {
            Asks = new SkillQuestionTarget(WorkflowRunId.From("pr-review@1:1"), NodeId.From("skill"), Item: null),
        };
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;
        _s.Files.EndTurn(Launch, settled.AddSeconds(-3));   // the turn that asked
        var port = new ClosingQuestionPort();
        var watched = Watching(port).Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);

        var prompted = false;
        _s.Files.OnceAfterTurnRead(settled.AddSeconds(-2), () =>
        {
            _s.Files.StartTurn(Launch);
            _s.Files.Prompt(Launch, _s.Now);
            prompted = true;
        });
        _s.Files.EndTurn(Launch, settled.AddSeconds(-2));   // a turn with no prompt of the owner's, a background task's notice
        await TwoMorePolls(stop.Token);
        var seen = (prompted, port.Closed, OwnerWaitingRows(), _s.Files.OwnerWaiting(Launch));
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        _ = await watched;

        Assert.Equal((true, 0, 1, true), seen);
    }

    [Theory]
    [InlineData(SessionEndReason.Idle)]
    [InlineData(SessionEndReason.Exit)]
    public async Task A_session_that_ends_before_its_question_was_read_at_a_turn_end_keeps_the_question(SessionEndReason reason)   // GH-5696-PH2
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        _sessions.End(Launch, reason, exitCode: 0);

        var ended = await Watching().Watch(watch, static () => { }, Token);

        Assert.Equal("which base branch?", ended.Question);
        Assert.Null(ended.Outcome);
    }

    [Fact]
    public async Task A_session_that_ends_after_a_newer_prompt_does_not_report_the_answered_question_again()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        Question();
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(_limit, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token, limit.Token);
        var settled = _s.Now - SkillStepWatching.Settle;
        _s.Files.EndTurn(Launch, settled.AddSeconds(-2));   // the turn that asked, so a later prompt answers it
        var watched = Watching().Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        await TwoMorePolls(stop.Token);

        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, settled.AddSeconds(-1));
        await TwoMorePolls(stop.Token);
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        var ended = await watched;

        Assert.Null(ended.Question);
    }

    // The session's state, with a step run inside one poll: after it has read the owner's prompt and before it reads the turn's end.
    private sealed class BetweenTheReads(IAgentSessions sessions) : IAgentSessions
    {
        private Action? _next;

        public void Once(Action step) => Volatile.Write(ref _next, step);

        public ValueTask<Kernel.Result<AgentSessionState>> Watch(LaunchId launch, CancellationToken cancellationToken)
        {
            Interlocked.Exchange(ref _next, value: null)?.Invoke();
            return sessions.Watch(launch, cancellationToken);
        }

        public ValueTask<Kernel.Result<long>> Usage(LaunchId launch, CancellationToken cancellationToken) => sessions.Usage(launch, cancellationToken);
    }

    private sealed class NoInstances : IInstanceReader
    {
        public ValueTask<Kernel.Result<InstanceView>> Get(InstanceAddress address, CancellationToken cancellationToken) =>
            throw new NotSupportedException("a graph node's launch has no instance");
    }
}
