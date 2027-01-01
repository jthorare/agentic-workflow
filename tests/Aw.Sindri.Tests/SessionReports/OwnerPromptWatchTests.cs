using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>Which prompts close a session's question, also in a watch that did not see it asked (issue 5956). A real result file in a temp directory, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class OwnerPromptWatchTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("aw-owner-prompt-").FullName;
    private readonly SessionHarness _s = new();
    private readonly FakeAgentSessions _sessions = new();
    private readonly ClosingQuestionPort _port = new();
    private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(10), TimeProvider.System);
    private int _polls;

    private static LaunchId Launch => A.FirstLaunchId;

    private DateTimeOffset Settled => _s.Now - SkillStepWatching.Settle;

    public void Dispose()
    {
        _limit.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    // The question's file is five minutes old, and the seed prompt older still.
    private async Task Asked()
    {
        await _s.Started(run: "pr-review@1:1", node: "skill");
        var path = SkillLaunchEnv.ResultFileOf(_directory, Launch);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, """{"skill":"review","waiting":"which base branch?"}""", _limit.Token);
        File.SetLastWriteTimeUtc(path, _s.Now.AddMinutes(-5).UtcDateTime);
        _s.Files.Prompt(Launch, _s.Now.AddMinutes(-9));
    }

    private Task<SkillNodeEnded> Watch()
    {
        var watch = new SkillWatch(Launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10))
        {
            Asks = new SkillQuestionTarget(WorkflowRunId.From("pr-review@1:1"), NodeId.From("skill"), Item: null),
        };
        var recorder = new AgentLaunchRecorder(_s.Views.Slice.Store, _s.Views.Slice.Held, _s.Views.Slice.Events, _s.Liveness, _s.Views.Slice.Clock);
        return new SkillNodeWatching(_sessions, _s.Files, recorder, new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), _s.Views.Slice.Clock, questions: _port)
            .Watch(watch, () => Interlocked.Increment(ref _polls), _limit.Token);
    }

    // The first poll may have started before the caller's change; the second saw it whole.
    private async Task TwoMorePolls()
    {
        var seen = Volatile.Read(ref _polls);
        while (Volatile.Read(ref _polls) < seen + 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, _limit.Token);
        }
    }

    private Task<SkillNodeEnded> End(Task<SkillNodeEnded> watched)
    {
        _sessions.End(Launch, SessionEndReason.Exit, exitCode: 0);
        return watched;
    }

    private string Waits() =>
        string.Join(',', _s.Views.Slice.Store.Events.Where(static e => e.Envelope.Type == EventTypes.LaunchOwnerWaiting).Select(e => _s.Views.Slice.Events.Payload<LaunchOwnerWaiting>(e).Value.Reason));

    [Fact]
    public async Task A_background_tasks_notice_leaves_the_question_open_while_its_turn_runs_and_after_it_ends()
    {
        await Asked();
        _s.Files.EndTurn(Launch, Settled.AddSeconds(-9));
        var watched = Watch();
        await TwoMorePolls();

        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, Settled.AddSeconds(-6), owner: false);
        await TwoMorePolls();
        _s.Files.EndTurn(Launch, Settled.AddSeconds(-3));
        await TwoMorePolls();
        var ended = await End(watched);

        Assert.Equal((1, 0), (_port.Posted, _port.Closed));
        Assert.Equal("question", Waits());
        Assert.True(_s.Files.OwnerWaiting(Launch));
        Assert.Equal("which base branch?", ended.Question);
    }

    // The owner answered the first question, the agent wrote 'result' and ended its turn, and a notice ran another turn before that end had settled.
    private async Task<Task<SkillNodeEnded>> NoticeBeforeTheTurnEndIsRead(string result)
    {
        await Asked();
        _s.Files.EndTurn(Launch, Settled.AddSeconds(-20));
        var watched = Watch();
        await TwoMorePolls();
        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, Settled.AddSeconds(-15));
        await TwoMorePolls();
        Assert.Equal((1, 1), (_port.Posted, _port.Closed));

        var path = SkillLaunchEnv.ResultFileOf(_directory, Launch);
        await File.WriteAllTextAsync(path, result, _limit.Token);
        File.SetLastWriteTimeUtc(path, _s.Now.AddSeconds(-6).UtcDateTime);
        _s.Files.EndTurn(Launch, _s.Now.AddSeconds(-5));
        await TwoMorePolls();
        _s.Files.StartTurn(Launch);
        _s.Files.Prompt(Launch, _s.Now.AddSeconds(-4), owner: false);
        _s.Files.EndTurn(Launch, _s.Now.AddSeconds(-3));
        _s.Views.Slice.Clock.Advance(SkillStepWatching.Settle);
        return watched;
    }

    [Fact]
    public async Task A_notice_before_the_turn_end_is_read_does_not_lose_the_next_question()
    {
        var watched = await NoticeBeforeTheTurnEndIsRead("""{"skill":"review","waiting":"squash or merge?"}""");
        await TwoMorePolls();
        var ended = await End(watched);

        Assert.Equal((2, 1), (_port.Posted, _port.Closed));
        Assert.Equal("squash or merge?", ended.Question);
    }

    [Fact]
    public async Task A_notice_before_the_turn_end_is_read_does_not_lose_the_finished_result()
    {
        var review = Path.Combine(_directory, "review.md");
        await File.WriteAllTextAsync(review, "fine", _limit.Token);
        var watched = await NoticeBeforeTheTurnEndIsRead($$"""{"skill":"review","verdict":"PASS","review_file":"{{review}}"}""");

        var ended = await watched;   // the session is still live: the result alone ends the watch

        Assert.Equal("pass", ended.Outcome);
    }

    [Fact]
    public async Task An_answer_typed_before_a_restarted_watch_read_the_old_turn_closes_the_question_once()
    {
        await Asked();
        _s.Files.Prompt(Launch, Settled.AddSeconds(-6));   // the hook deleted the turn-end file, and the agent works
        var watched = Watch();
        await TwoMorePolls();
        await TwoMorePolls();
        Assert.Equal((0, 1), (_port.Posted, _port.Closed));

        var ended = await End(watched);

        Assert.Null(ended.Question);
    }

    [Fact]
    public async Task An_answer_within_the_settle_window_never_posts_the_question_it_answered()
    {
        await Asked();
        _s.Files.Prompt(Launch, Settled.AddSeconds(-6));
        _s.Files.EndTurn(Launch, Settled.AddSeconds(-3));   // the first turn end this watch reads; the agent left the file as it was
        var watched = Watch();
        await TwoMorePolls();
        _ = await End(watched);

        Assert.Equal(0, _port.Posted);
        Assert.Equal("noResult", Waits());
        Assert.True(_s.Files.OwnerWaiting(Launch), "the agent sits at its prompt, so the idle sweep leaves it alone");
    }

    // why: a reply sent from the CLI presses Enter first and records its text a moment later; the watch must not record "answered in the terminal" before it
    [Fact]
    public async Task A_prompt_of_this_moment_is_left_to_the_reply_that_sent_it()
    {
        await Asked();
        _s.Files.Prompt(Launch, _s.Now);
        var watched = Watch();
        await TwoMorePolls();
        Assert.Equal(0, _port.Closed);

        _s.Views.Slice.Clock.Advance(SkillNodeWatching.AnswerGrace);
        await TwoMorePolls();
        _ = await End(watched);

        Assert.Equal(1, _port.Closed);
    }
}
