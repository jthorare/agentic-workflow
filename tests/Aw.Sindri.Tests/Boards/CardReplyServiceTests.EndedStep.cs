using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which workflow step's agent a wake may continue once the card's runs are over (issue 6752).</summary>
public sealed partial class CardReplyServiceTests
{
    private const string StepRun = "dev@3:1";

    private static readonly LaunchId _laterStep = LaunchId.From("LCH-" + new string('d', 32));

    [Theory]
    [InlineData("succeeded")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public async Task The_last_step_agent_of_a_finished_run_can_go_on(string status)
    {
        var found = await FindStep(await StepCard(), Run(StepRun, status), Step(_runLaunch, sequence: 1), Step(_laterStep, sequence: 2));

        Assert.Equal((_laterStep.Value, (LaunchId?)_laterStep), (found?.Seen, found?.Gone?.Id));
    }

    // why: an idle end is recorded some seconds before the run closes; a message then must not be lost (issue 6752)
    [Theory]
    [InlineData("owner")]
    [InlineData("mate")]
    public async Task A_message_between_the_idle_end_and_the_runs_end_is_kept_and_later_reaches_the_resumed_agent(string source)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var step = Step(_launch, sequence: 1) with { Ended = new LaunchEnd(SessionEndReason.Idle, ExitCode: null, KnownInstants.Epoch) };
        var views = new Launches(step) { Runs = [Run(StepRun, "running")] };

        var told = await Waker(w, views).Handle(Wake(First) with { Source = source }, Token);
        var delivery = Delivery(w, views);
        Assert.True((await delivery.Pass(Token)).IsSuccess);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("queued", told.Value.Outcome);
        Assert.Contains("run is still open", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));

        views.Runs = [Run(StepRun, "failed")];
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchId?)_launch, asked.Resumes);
        Assert.Equal([_launch], w.Launcher.Stops.Distinct());

        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, Sequence = 2 });
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.Contains(Line, Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);   // fenced unless the owner wrote it
    }

    [Theory]
    [InlineData("running")]
    [InlineData("waiting")]
    public async Task A_step_agent_is_not_continued_while_a_run_of_the_card_is_open(string status)
    {
        var found = await FindStep(await StepCard(), Run(StepRun, "succeeded"), Run("dev@3:2", status), Step(_runLaunch, sequence: 1));

        Assert.Null(found);
    }

    [Fact]
    public async Task A_step_agent_that_ended_as_idle_in_a_finished_run_can_go_on()
    {
        var found = await FindStep(await StepCard(), Run(StepRun, "failed"), Step(_runLaunch, sequence: 1) with { Ended = new LaunchEnd(SessionEndReason.Idle, ExitCode: null, KnownInstants.Epoch) });

        Assert.Equal((LaunchId?)_runLaunch, found?.Gone?.Id);
    }

    [Fact]
    public async Task A_step_agent_of_another_cards_run_is_not_continued()
    {
        var found = await FindStep(await StepCard(), Run(StepRun, "succeeded", card: "crd-2"), Step(_runLaunch, sequence: 1));

        Assert.Null(found);
    }

    [Fact]
    public async Task A_step_agent_that_is_not_proven_gone_is_named_and_not_continued()
    {
        var found = await FindStep(await StepCard(), Run(StepRun, "failed"), Step(_runLaunch, sequence: 1), Step(_laterStep, sequence: 2) with { Ended = new LaunchEnd(SessionEndReason.Lost, ExitCode: null, KnownInstants.Epoch) });

        Assert.Equal(_laterStep.Value, found?.Seen);
        Assert.Null(found?.Gone);
    }

    // why: Codex and Antigravity report their id after the start, so it is the reported one that a resume uses
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task The_last_step_agent_can_go_on_whatever_agent_it_was(string agent)
    {
        var last = Step(_laterStep, sequence: 2) with { Target = AgentId.From(agent), SessionId = null, ReportedSessionId = SessionId.From(EndedConversation) };

        var found = await FindStep(await StepCard(), Run(StepRun, "succeeded"), Step(_runLaunch, sequence: 1), last);

        Assert.Equal((LaunchId?)_laterStep, found?.Gone?.Id);
    }

    // why: an older step's agent does not know what the last one did
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task A_last_step_agent_that_can_not_be_resumed_is_not_replaced_by_an_older_one(string agent)
    {
        var last = Step(_laterStep, sequence: 2) with { Target = AgentId.From(agent), SessionId = null };

        var found = await FindStep(await StepCard(), Run(StepRun, "succeeded"), Step(_runLaunch, sequence: 1), last);

        Assert.Null(found);
    }

    // why: nothing proves such a session gone, so an agent beside it could change the same branch
    [Fact]
    public async Task A_linked_session_Sindri_did_not_start_keeps_a_step_agent_from_being_continued()
    {
        var card = await StepCard();
        var foreign = card with { Links = [.. card.Links, card.Links[0] with { Reference = "claude-code:11111111-1111-4111-8111-111111111111" }] };

        var found = await FindStep(foreign, Run(StepRun, "succeeded"), Step(_runLaunch, sequence: 1));

        Assert.Null(found);
    }

    // why: a restart can come between the link of the resumed session and the request for it
    [Fact]
    public async Task A_link_to_a_resume_that_was_never_asked_leaves_the_step_agent_to_go_on()
    {
        var card = await StepCard();
        var named = "claude-code/" + LaunchSessionName.For(CardAgentResume.Id(_runLaunch, 0));
        var linked = card with { Links = [.. card.Links, card.Links[0] with { Reference = named }] };

        var found = await FindStep(linked, Run(StepRun, "succeeded"), Step(_runLaunch, sequence: 1));

        Assert.Equal((LaunchId?)_runLaunch, found?.Gone?.Id);
    }

    // The card as a run leaves it: the step's session is linked (issue 6294).
    private static async Task<BoardCardDetail> StepCard() =>
        (await new OneCard("claude-code/" + LaunchSessionName.For(_runLaunch)).Get(_card, Token)).Value!;

    private static async Task<CardConversation?> FindStep(BoardCardDetail card, params object[] rows)
    {
        var found = await new CardStepResume(new StepViews(rows), new CardAgentProof(TimeProvider.System)).Find(card, Token);
        Assert.True(found.IsSuccess, found.IsError ? found.Error.Message : null);
        return found.Value;
    }

    private static LaunchRow Step(LaunchId launch, long sequence) =>
        Ended(SessionEndReason.Exit) with { Id = launch, ChosenBy = "engine", Step = new LaunchStep(State: "build", Run: StepRun, Node: "build"), Sequence = sequence };

    private static WorkflowRunRow Run(string id, string status, string card = "crd-1") =>
        new(WorkflowRunId.From(id), WorkflowId.From("WF-00000000000000000000000000000001"), 3, $$$"""{"kind":"manual","payload":{"cardId":"{{{card}}}"}}""", status,
            Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1);

    /// <summary>The launches and the workflow runs a test gives it.</summary>
    private sealed class StepViews(object[] rows) : IViewReader
    {
        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. rows.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
