using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The 'skill-sessions' source (issue 4966): a 'run_skill' session that sits at its prompt is one decision keyed by its launch, whose version is the turn it stopped on.</summary>
[Lane(TestLane.Unit)]
public sealed class SkillSessionSourceTests
{
    private const string Run = "nightly@2:7";

    private static readonly string _key = HomeDecisionIdentity.Launch(A.FirstLaunchId.Value);

    private readonly ViewsHarness _v = new();
    private readonly FakeLaunchFiles _files = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _v.Slice.Clock.GetUtcNow();

    private SkillSessionSource Source(ILaunchViews? launches = null) => new(_files, launches ?? new LaunchViews(_v.Views), _v.Views, new PassThroughScrubber());

    private async Task<IReadOnlyList<HomeSighting>> Read(IReadOnlyList<HomeRow>? held = null)
    {
        var read = await Source().Read(held ?? [], Now, Token);
        Assert.True(read.Read.Ok, read.Read.Reason);
        return read.Sightings;
    }

    // The rows Home holds once the sightings are raised.
    private IReadOnlyList<HomeRow> Held(IReadOnlyList<HomeSighting> sightings) => HomePlanFold.Apply([], HomeDecisionReconcile.Plan(sightings, [], [], Now));

    // A run_skill session in repo 'demo' whose turn ended with a question; the engine marked it.
    private async Task Asked(string? question = "Which branch?")
    {
        await _v.Item(RepoName.From("demo"));
        await _v.Request();
        await _v.Start(session: SessionId.From("ses-1"), state: "ship", run: Run, node: "ship");
        await Stops(question);
    }

    // The session's turn ends and the engine, once it settled, says the owner is needed.
    private async Task Stops(string? question)
    {
        _files.Open(A.FirstLaunchId);
        _files.EndTurn(A.FirstLaunchId, Now);
        _v.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        _files.MarkOwnerWaiting(A.FirstLaunchId, waiting: true);
        await _v.WaitOnOwner(question);
    }

    [Fact]
    public async Task A_session_that_asked_is_one_sighting_keyed_by_its_launch_with_the_items_repo()
    {
        await Asked();

        var seen = Assert.Single(await Read());

        Assert.Equal(_key, seen.Key);
        Assert.Equal(new HomeSurface("skill-sessions", A.FirstLaunchId.Value), seen.Surface);
        Assert.Equal((HomeKind.AgentAsking, "Which branch?", "demo"), (seen.Row.Kind, seen.Row.Title, seen.Row.Repo?.Value));
        Assert.Equal((HomeUrgency.Blocking, "Answer the skill's question"), (seen.Urgency, seen.NextAction));
        Assert.Equal("sindri:run:" + Run, Assert.Single(seen.Row.Links).Id.Value);
        Assert.Equal("ses-1", seen.CardHint?.Session);
        Assert.NotNull(seen.Facts.Version);
        Assert.False(seen.Answered);
    }

    [Fact]
    public async Task A_stop_without_a_result_says_so()
    {
        await Asked(question: null);

        var seen = Assert.Single(await Read());

        Assert.Equal(("A skill session stopped without a result", "Look at the session"), (seen.Row.Title, seen.NextAction));
    }

    [Fact]
    public async Task A_turn_that_runs_again_is_only_not_reported_since_a_prompt_does_not_prove_an_answer()
    {
        await Asked();
        var held = Held(await Read());
        _files.StartTurn(A.FirstLaunchId);
        _files.Prompt(A.FirstLaunchId, Now);

        var sightings = await Read(held);

        Assert.Empty(sightings);
        var plan = HomeDecisionReconcile.Plan(sightings, [new HomeSourceRead("skill-sessions", Ok: true)], held, Now);
        Assert.Empty(plan.Settled);
        _ = Assert.Single(plan.Cleared);
    }

    [Fact]
    public async Task The_next_turn_that_stops_is_a_new_version_of_the_same_decision()
    {
        await Asked();
        var first = Assert.Single(await Read());
        _files.StartTurn(A.FirstLaunchId);
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        await Stops("Squash or merge?");

        var second = Assert.Single(await Read());

        Assert.Equal(first.Key, second.Key);
        Assert.NotEqual(first.Facts.Version, second.Facts.Version, StringComparer.Ordinal);
        Assert.Equal("Squash or merge?", second.Row.Title);
    }

    [Fact]
    public async Task A_turn_end_the_engine_has_not_read_yet_waits_a_minute_and_then_the_old_ask_stands()
    {
        await Asked();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        _files.EndTurn(A.FirstLaunchId, Now);   // a background task's notice ran a turn; the result file did not change

        Assert.Empty(await Read());

        _v.Slice.Clock.Advance(SkillSessionSource.Settle);
        Assert.Equal("Which branch?", Assert.Single(await Read()).Row.Title);
    }

    [Fact]
    public async Task A_question_the_agent_was_prompted_past_is_not_reported_again()   // GH-5917
    {
        await Asked();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        _files.Prompt(A.FirstLaunchId, Now);   // the answer reached the agent
        _files.EndTurn(A.FirstLaunchId, Now.AddSeconds(5));
        _v.Slice.Clock.Advance(SkillSessionSource.Settle + TimeSpan.FromSeconds(5));

        Assert.Empty(await Read());

        await Stops("Squash or merge?");
        Assert.Equal("Squash or merge?", Assert.Single(await Read()).Row.Title);
    }

    [Fact]
    public async Task A_background_tasks_notice_does_not_take_the_question_away()   // issue 5956
    {
        _files.Prompt(A.FirstLaunchId, Now);
        await Asked();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        _files.Prompt(A.FirstLaunchId, Now, owner: false);
        _files.EndTurn(A.FirstLaunchId, Now.AddSeconds(5));
        _v.Slice.Clock.Advance(SkillSessionSource.Settle + TimeSpan.FromSeconds(5));

        Assert.Equal("Which branch?", Assert.Single(await Read()).Row.Title);
    }

    [Fact]
    public async Task An_ended_session_is_reported_as_answered()
    {
        await Asked();
        var held = Held(await Read());
        await _v.End();
        _files.Forget(A.FirstLaunchId);

        var seen = Assert.Single(await Read(held));

        Assert.True(seen.Answered);
        Assert.Equal(_key, seen.Key);
    }

    [Fact]
    public async Task A_session_a_person_took_over_or_one_of_no_run_is_not_reported()
    {
        await Asked();
        _files.MarkTakenOver(A.FirstLaunchId, taken: true);
        Assert.Empty(await Read());

        var other = LaunchId.From("LCH-" + new string('0', 31) + "2");
        await _v.Request(other);
        await _v.Start(other);
        await _v.WaitOnOwner("No run?", other);
        _files.Open(other);
        _files.EndTurn(other, Now);
        _files.MarkOwnerWaiting(other, waiting: true);
        Assert.Empty(await Read());
    }

    [Fact]
    public async Task A_launches_view_that_cannot_be_read_is_a_failed_read_not_an_empty_one()
    {
        await Asked();

        var read = await Source(new BrokenLaunches()).Read([], Now, Token);

        Assert.False(read.Read.Ok);
        Assert.Contains(SindriErrors.NotRunning.Code, read.Read.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unreadable_launch_directory_fails_the_source_instead_of_throwing_or_clearing_rows(bool accessDenied)
    {
        var failing = new ThrowingLaunchFiles(accessDenied ? new UnauthorizedAccessException("permission denied") : new IOException("directory vanished"));
        var source = new SkillSessionSource(failing, new LaunchViews(_v.Views), _v.Views, new PassThroughScrubber());

        var read = await source.Read([], Now, Token);

        Assert.False(read.Read.Ok);
        Assert.False(read.Read.NotSetUp);
        Assert.Empty(read.Sightings);
        Assert.Contains("the launch files could not be read", read.Read.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_live_waiting_launch_is_read_once_per_tick_even_when_already_held_open()
    {
        await Asked();
        var held = Held(await Read());
        var counting = new CountingLaunchViews(new LaunchViews(_v.Views));

        var read = await Source(counting).Read(held, Now, Token);

        Assert.True(read.Read.Ok, read.Read.Reason);
        _ = Assert.Single(read.Sightings);
        Assert.Equal(1, counting.GetCalls);
    }

    private sealed class CountingLaunchViews(ILaunchViews inner) : ILaunchViews
    {
        public int GetCalls { get; private set; }

        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken)
        {
            GetCalls++;
            return inner.Get(launch, cancellationToken);
        }

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => inner.ForItem(item, cancellationToken);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => inner.ForRepo(repo, cancellationToken);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => inner.Since(since, cancellationToken);
    }

    private sealed class ThrowingLaunchFiles(Exception exception) : ILaunchFiles
    {
        public void MarkQuotaRefused(LaunchId launch) => throw exception;

        public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) => throw exception;

        public DateTimeOffset? TurnEndedAt(LaunchId launch) => null;

        public DateTimeOffset? TurnFailedAt(LaunchId launch) => null;

        public bool ToolRunning(LaunchId launch) => false;

        public bool BackgroundRunning(LaunchId launch) => false;

        public DateTimeOffset? NudgedAt(LaunchId launch) => null;

        public void MarkNudged(LaunchId launch, DateTimeOffset at)
        {
        }

        public DateTimeOffset? RemindedAt(LaunchId launch) => null;

        public void MarkReminded(LaunchId launch, DateTimeOffset at)
        {
        }

        public void Forget(LaunchId launch)
        {
        }

        public IReadOnlyList<LaunchId> Launches() => throw exception;

        public IReadOnlyList<LaunchId> SessionHomeLaunches() => [];

        public int SweepStale(DateTimeOffset now, TimeSpan olderThan, Func<LaunchId, bool> live) => 0;
    }

    private sealed class BrokenLaunches : ILaunchViews
    {
        private static readonly Error _error = SindriErrors.NotRunning.With("the views are down");

        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<Result<LaunchRow?>>(_error);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_error);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_error);

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<LaunchRow>>>(_error);
    }
}
